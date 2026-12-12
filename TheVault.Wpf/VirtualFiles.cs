using System.IO.Pipelines;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;
using FILETIME = System.Runtime.InteropServices.ComTypes.FILETIME;
using STATSTG = System.Runtime.InteropServices.ComTypes.STATSTG;

namespace TheVault.Wpf;

/// <summary>
/// Hands vault files to Windows as virtual files (FileGroupDescriptorW + FileContents). Explorer, the desktop
/// and other shell drop targets ask for each file's content only when they write it, and this object
/// decrypts straight into the stream they read: no plaintext copy is ever written to a temporary folder.
/// The same object serves drag-and-drop and the clipboard. When the session closes,
/// <see cref="VirtualFileTransfer.RevokeAll"/> cancels running transfers and takes the object off the clipboard.
/// </summary>
internal sealed class VirtualFileDataObject : ComDataObject, IDataObjectAsyncCapability
{
    private const int DV_E_FORMATETC = unchecked((int)0x80040064);
    private const int E_FAIL = unchecked((int)0x80004005);
    private const int E_NOTIMPL = unchecked((int)0x80004001);
    private const int OLE_E_ADVISENOTSUPPORTED = unchecked((int)0x80040003);
    private const int S_OK = 0;
    private const int S_FALSE = 1;

    private static readonly short DescriptorFormat = Format("FileGroupDescriptorW");
    private static readonly short ContentsFormat = Format("FileContents");
    private static readonly short PreferredEffectFormat = Format("Preferred DropEffect");

    private readonly IVaultClient _client;
    private readonly IReadOnlyList<VaultEntryView> _selection;
    private readonly short? _internalFormat;
    private readonly CancellationToken _revoked;
    private readonly Lazy<VaultExportPlan> _plan;
    private bool _asyncMode = true;
    private bool _inOperation;

    /// <param name="internalFormat">Clipboard format name that marks an in-app drag (answered with a dummy
    /// value); <c>null</c> for the clipboard.</param>
    public VirtualFileDataObject(IVaultClient client, IReadOnlyList<VaultEntryView> selection, string? internalFormat, CancellationToken revoked)
    {
        _client = client;
        _selection = selection;
        _internalFormat = internalFormat is null ? null : Format(internalFormat);
        _revoked = revoked;
        // Built on first use (the drop), off the UI thread: folders are expanded with one snapshot each.
        _plan = new Lazy<VaultExportPlan>(() =>
            Task.Run(() => VaultExportPlan.CreateAsync(_client, _selection, _revoked)).GetAwaiter().GetResult(),
            LazyThreadSafetyMode.ExecutionAndPublication);
    }

    internal VaultExportPlan Plan => _plan.Value;

    private static short Format(string name) => unchecked((short)DataFormats.GetDataFormat(name).Id);

    public void GetData(ref FORMATETC format, out STGMEDIUM medium)
    {
        medium = default;
        if (_revoked.IsCancellationRequested)
            throw new COMException(null, E_FAIL);
        try
        {
            if (format.cfFormat == DescriptorFormat && format.tymed.HasFlag(TYMED.TYMED_HGLOBAL))
            {
                medium = HGlobal(BuildDescriptor(Plan.Items));
                return;
            }
            if (format.cfFormat == ContentsFormat && format.tymed.HasFlag(TYMED.TYMED_ISTREAM)
                && format.lindex >= 0 && format.lindex < Plan.Items.Count && !Plan.Items[format.lindex].IsDirectory)
            {
                VaultExportItem item = Plan.Items[format.lindex];
                var stream = new VaultReadStream(item, (destination, token) =>
                    _client.ExportToStreamAsync(item.VaultPath, destination, new VaultExecutionOptions { CancellationToken = token }), _revoked);
                medium = new STGMEDIUM { tymed = TYMED.TYMED_ISTREAM, unionmember = Marshal.GetComInterfaceForObject(stream, typeof(IStream)) };
                return;
            }
            if (format.cfFormat == PreferredEffectFormat && format.tymed.HasFlag(TYMED.TYMED_HGLOBAL))
            {
                medium = HGlobal(BitConverter.GetBytes((int)DragDropEffects.Copy));
                return;
            }
            if (_internalFormat == format.cfFormat && format.tymed.HasFlag(TYMED.TYMED_HGLOBAL))
            {
                medium = HGlobal([1]);
                return;
            }
        }
        catch (Exception ex) when (ex is not COMException)
        {
            throw new COMException(ExplorerDialog.DescribeError(ex), E_FAIL);
        }
        throw new COMException(null, DV_E_FORMATETC);
    }

    public void GetDataHere(ref FORMATETC format, ref STGMEDIUM medium) => throw new COMException(null, E_NOTIMPL);

    public int QueryGetData(ref FORMATETC format)
    {
        if (_revoked.IsCancellationRequested)
            return DV_E_FORMATETC;
        bool known = format.cfFormat == DescriptorFormat || format.cfFormat == PreferredEffectFormat ||
            (_internalFormat is { } own && format.cfFormat == own);
        if (known && format.tymed.HasFlag(TYMED.TYMED_HGLOBAL))
            return S_OK;
        return format.cfFormat == ContentsFormat && format.tymed.HasFlag(TYMED.TYMED_ISTREAM) ? S_OK : DV_E_FORMATETC;
    }

    public int GetCanonicalFormatEtc(ref FORMATETC formatIn, out FORMATETC formatOut)
    {
        formatOut = formatIn;
        formatOut.ptd = IntPtr.Zero;
        return E_NOTIMPL;
    }

    /// <summary>Drop targets report what they did ("Performed DropEffect", "Paste Succeeded"); a move is
    /// never honored by deleting vault files, so the notes are accepted and ignored.</summary>
    public void SetData(ref FORMATETC formatIn, ref STGMEDIUM medium, bool release)
    {
        if (release)
            OleNative.ReleaseStgMedium(ref medium);
    }

    public IEnumFORMATETC EnumFormatEtc(DATADIR direction)
    {
        if (direction != DATADIR.DATADIR_GET)
            throw new COMException(null, E_NOTIMPL);
        var formats = new List<FORMATETC>
        {
            Entry(DescriptorFormat, TYMED.TYMED_HGLOBAL, -1),
            Entry(ContentsFormat, TYMED.TYMED_ISTREAM, -1),
            Entry(PreferredEffectFormat, TYMED.TYMED_HGLOBAL, -1)
        };
        if (_internalFormat is { } own)
            formats.Add(Entry(own, TYMED.TYMED_HGLOBAL, -1));
        Marshal.ThrowExceptionForHR(OleNative.SHCreateStdEnumFmtEtc((uint)formats.Count, formats.ToArray(), out IEnumFORMATETC enumerator));
        return enumerator;
    }

    public int DAdvise(ref FORMATETC format, ADVF advf, IAdviseSink sink, out int connection)
    {
        connection = 0;
        return OLE_E_ADVISENOTSUPPORTED;
    }

    public void DUnadvise(int connection) => throw new COMException(null, OLE_E_ADVISENOTSUPPORTED);

    public int EnumDAdvise(out IEnumSTATDATA? enumAdvise)
    {
        enumAdvise = null;
        return OLE_E_ADVISENOTSUPPORTED;
    }

    // IDataObjectAsyncCapability: lets the shell copy in the background instead of inside the drop.
    public void SetAsyncMode(int doOpAsync) => _asyncMode = doOpAsync != 0;
    public void GetAsyncMode(out int isOpAsync) => isOpAsync = _asyncMode ? 1 : 0;
    public void StartOperation(IntPtr reserved) => _inOperation = true;
    public void InOperation(out int inAsyncOp) => inAsyncOp = _inOperation ? 1 : 0;
    public void EndOperation(int result, IntPtr reserved, uint effects) => _inOperation = false;

    private static FORMATETC Entry(short format, TYMED tymed, int index) => new()
    {
        cfFormat = format, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = index, ptd = IntPtr.Zero, tymed = tymed
    };

    /// <summary>FILEGROUPDESCRIPTORW: a count, then one 592-byte FILEDESCRIPTORW per entry.</summary>
    internal static byte[] BuildDescriptor(IReadOnlyList<VaultExportItem> items)
    {
        const int FD_ATTRIBUTES = 0x4, FD_WRITESTIME = 0x20, FD_FILESIZE = 0x40, FD_PROGRESSUI = 0x4000;
        const uint FD_UNICODE = 0x80000000;
        const int FILE_ATTRIBUTE_DIRECTORY = 0x10, FILE_ATTRIBUTE_NORMAL = 0x80;
        const int DescriptorSize = 592, NameOffset = 72, NameChars = 260;

        byte[] buffer = new byte[4 + items.Count * DescriptorSize];
        BitConverter.TryWriteBytes(buffer.AsSpan(0, 4), items.Count);
        for (int i = 0; i < items.Count; i++)
        {
            VaultExportItem item = items[i];
            Span<byte> d = buffer.AsSpan(4 + i * DescriptorSize, DescriptorSize);
            uint flags = FD_UNICODE | FD_ATTRIBUTES | FD_PROGRESSUI;
            if (!item.IsDirectory)
                flags |= FD_FILESIZE;
            if (item.ModifiedUtc is not null)
                flags |= FD_WRITESTIME;
            BitConverter.TryWriteBytes(d[0..4], flags);
            BitConverter.TryWriteBytes(d[36..40], item.IsDirectory ? FILE_ATTRIBUTE_DIRECTORY : FILE_ATTRIBUTE_NORMAL);
            if (item.ModifiedUtc is { } modified)
                BitConverter.TryWriteBytes(d[56..64], modified.UtcDateTime.ToFileTimeUtc());
            BitConverter.TryWriteBytes(d[64..68], (uint)((ulong)item.Size >> 32));
            BitConverter.TryWriteBytes(d[68..72], (uint)((ulong)item.Size & 0xFFFFFFFF));
            string name = item.WindowsPath;
            if (name.Length >= NameChars)
                throw new InvalidOperationException("Relative path too long: " + name);
            MemoryMarshal.AsBytes(name.AsSpan()).CopyTo(d[NameOffset..]);
        }
        return buffer;
    }

    private static STGMEDIUM HGlobal(byte[] bytes)
    {
        IntPtr handle = OleNative.GlobalAlloc(OleNative.GMEM_MOVEABLE | OleNative.GMEM_ZEROINIT, (UIntPtr)Math.Max(bytes.Length, 1));
        if (handle == IntPtr.Zero)
            throw new OutOfMemoryException();
        IntPtr target = OleNative.GlobalLock(handle);
        try { Marshal.Copy(bytes, 0, target, bytes.Length); }
        finally { OleNative.GlobalUnlock(handle); }
        return new STGMEDIUM { tymed = TYMED.TYMED_HGLOBAL, unionmember = handle };
    }
}

/// <summary>
/// A read-only, forward-only COM stream whose bytes are decrypted on demand: the first Read starts the
/// export into a pipe and each Read takes from it. An export error (integrity, revoked session) becomes a
/// read error for the consumer, never a short file. A transfer left unread for two minutes is cancelled,
/// so it cannot hold the vault's read lock indefinitely.
/// </summary>
internal sealed class VaultReadStream : IStream
{
    private const int STG_E_INVALIDFUNCTION = unchecked((int)0x80030001);
    private const int STG_E_ACCESSDENIED = unchecked((int)0x80030005);
    private const int STG_E_READFAULT = unchecked((int)0x8003001E);
    private const int E_NOTIMPL = unchecked((int)0x80004001);
    private static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(2);

    private readonly VaultExportItem _item;
    private readonly Func<Stream, CancellationToken, Task> _export;
    private readonly CancellationTokenSource _cancel;
    private readonly Pipe _pipe = new(new PipeOptions(pauseWriterThreshold: 4 << 20, resumeWriterThreshold: 2 << 20, useSynchronizationContext: false));
    private readonly object _sync = new();
    private Stream? _reader;
    private Timer? _watchdog;
    private long _position;
    private long _lastActivity = Environment.TickCount64;
    private bool _finished;

    public VaultReadStream(VaultExportItem item, Func<Stream, CancellationToken, Task> export, CancellationToken revoked)
    {
        _item = item;
        _export = export;
        _cancel = CancellationTokenSource.CreateLinkedTokenSource(revoked);
    }

    private Stream Start()
    {
        lock (_sync)
        {
            if (_reader is not null)
                return _reader;
            _reader = _pipe.Reader.AsStream();
            _watchdog = new Timer(_ =>
            {
                if (!_finished && Environment.TickCount64 - Interlocked.Read(ref _lastActivity) > IdleLimit.TotalMilliseconds)
                    Finish(cancel: true);
            }, null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
            _ = Task.Run(async () =>
            {
                try
                {
                    Stream writer = _pipe.Writer.AsStream(leaveOpen: true);
                    await _export(writer, _cancel.Token);
                    await writer.FlushAsync(_cancel.Token);
                    await _pipe.Writer.CompleteAsync();
                }
                catch (Exception ex)
                {
                    await _pipe.Writer.CompleteAsync(ex);
                }
            });
            return _reader;
        }
    }

    private void Finish(bool cancel)
    {
        lock (_sync)
        {
            if (_finished)
                return;
            _finished = true;
            if (cancel)
                _cancel.Cancel();
            _watchdog?.Dispose();
        }
    }

    public void Read(byte[] pv, int cb, IntPtr pcbRead)
    {
        Stream reader = Start();
        int total = 0;
        try
        {
            while (total < cb)
            {
                int read = reader.Read(pv, total, cb - total);
                if (read == 0)
                    break;
                total += read;
                Interlocked.Exchange(ref _lastActivity, Environment.TickCount64);
            }
        }
        catch (Exception ex)
        {
            Finish(cancel: true);
            throw new COMException(ex.Message, STG_E_READFAULT);
        }

        _position += total;
        if (total < cb)
        {
            Finish(cancel: false);
            if (_position != _item.Size)
                throw new COMException("The decrypted length does not match the file size.", STG_E_READFAULT);
        }
        if (pcbRead != IntPtr.Zero)
            Marshal.WriteInt32(pcbRead, total);
    }

    public void Write(byte[] pv, int cb, IntPtr pcbWritten) => throw new COMException(null, STG_E_ACCESSDENIED);

    /// <summary>Forward-only: only "where am I" and "stay here" are answered.</summary>
    public void Seek(long dlibMove, int dwOrigin, IntPtr plibNewPosition)
    {
        long target = dwOrigin switch
        {
            0 => dlibMove,
            1 => _position + dlibMove,
            2 => _item.Size + dlibMove,
            _ => -1
        };
        if (target != _position)
            throw new COMException(null, STG_E_INVALIDFUNCTION);
        if (plibNewPosition != IntPtr.Zero)
            Marshal.WriteInt64(plibNewPosition, _position);
    }

    public void SetSize(long libNewSize) => throw new COMException(null, STG_E_ACCESSDENIED);

    public void CopyTo(IStream pstm, long cb, IntPtr pcbRead, IntPtr pcbWritten)
    {
        byte[] buffer = new byte[81920];
        long copied = 0;
        IntPtr count = Marshal.AllocHGlobal(sizeof(int));
        try
        {
            while (copied < cb)
            {
                Read(buffer, (int)Math.Min(buffer.Length, cb - copied), count);
                int read = Marshal.ReadInt32(count);
                if (read == 0)
                    break;
                pstm.Write(buffer, read, IntPtr.Zero);
                copied += read;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(count);
        }
        if (pcbRead != IntPtr.Zero) Marshal.WriteInt64(pcbRead, copied);
        if (pcbWritten != IntPtr.Zero) Marshal.WriteInt64(pcbWritten, copied);
    }

    public void Commit(int grfCommitFlags) { }
    public void Revert() { }
    public void LockRegion(long libOffset, long cb, int dwLockType) => throw new COMException(null, STG_E_INVALIDFUNCTION);
    public void UnlockRegion(long libOffset, long cb, int dwLockType) => throw new COMException(null, STG_E_INVALIDFUNCTION);
    public void Clone(out IStream ppstm) => throw new COMException(null, E_NOTIMPL);

    public void Stat(out STATSTG pstatstg, int grfStatFlag)
    {
        const int STATFLAG_NONAME = 1;
        long time = _item.ModifiedUtc?.UtcDateTime.ToFileTimeUtc() ?? 0;
        var fileTime = new FILETIME { dwLowDateTime = unchecked((int)time), dwHighDateTime = (int)(time >> 32) };
        pstatstg = new STATSTG
        {
            type = 2, // STGTY_STREAM
            cbSize = _item.Size,
            pwcsName = (grfStatFlag & STATFLAG_NONAME) != 0 ? null! : Path.GetFileName(_item.WindowsPath),
            mtime = fileTime,
            grfMode = 0
        };
    }
}

/// <summary>Starts drags and clipboard copies of virtual files and revokes them when the session ends.</summary>
internal static class VirtualFileTransfer
{
    private static CancellationTokenSource _session = new();
    private static VirtualFileDataObject? _onClipboard;

    /// <summary>Cancelled when the session closes or locks.</summary>
    public static CancellationToken Token => _session.Token;

    /// <summary>Runs an OLE drag of <paramref name="data"/> (the call returns when it is dropped or cancelled).</summary>
    public static DragDropEffects DoDragDrop(VirtualFileDataObject data, DragDropEffects allowed)
    {
        EnsureOle();
        OleNative.DoDragDrop(data, new DropSource(), (int)allowed, out int effect);
        return (DragDropEffects)effect;
    }

    public static void SetClipboard(VirtualFileDataObject data)
    {
        EnsureOle();
        Marshal.ThrowExceptionForHR(OleNative.OleSetClipboard(data));
        _onClipboard = data;
    }

    public static bool OwnsClipboard => _onClipboard is { } data && OleNative.OleIsCurrentClipboard(data) == 0;

    /// <summary>The session ended: running transfers stop, and the clipboard no longer offers vault files
    /// (it is cleared, never flushed, so no plaintext is rendered into it).</summary>
    public static void RevokeAll()
    {
        _session.Cancel();
        _session.Dispose();
        _session = new CancellationTokenSource();
        if (OwnsClipboard)
            OleNative.OleSetClipboard(null);
        _onClipboard = null;
    }

    /// <summary>OLE drag and clipboard calls need OleInitialize on the UI thread; WPF only calls it on its
    /// own first clipboard or drag use. Repeated calls just count up.</summary>
    private static void EnsureOle()
    {
        if (_oleReady)
            return;
        Marshal.ThrowExceptionForHR(OleNative.OleInitialize(IntPtr.Zero));
        _oleReady = true;
    }

    private static bool _oleReady;

    private sealed class DropSource : IDropSource
    {
        private const int DRAGDROP_S_DROP = 0x00040100, DRAGDROP_S_CANCEL = 0x00040101, DRAGDROP_S_USEDEFAULTCURSORS = 0x00040102;
        private const int MK_LBUTTON = 0x1;

        public int QueryContinueDrag(int escapePressed, int keyState)
        {
            if (escapePressed != 0)
                return DRAGDROP_S_CANCEL;
            return (keyState & MK_LBUTTON) == 0 ? DRAGDROP_S_DROP : 0;
        }

        public int GiveFeedback(int effect) => DRAGDROP_S_USEDEFAULTCURSORS;
    }
}

[ComImport, Guid("00000121-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDropSource
{
    [PreserveSig] int QueryContinueDrag(int escapePressed, int keyState);
    [PreserveSig] int GiveFeedback(int effect);
}

/// <summary>IDataObjectAsyncCapability (IAsyncOperation): lets a drop target extract in the background.</summary>
[ComImport, Guid("3D8B0590-F691-11d2-8EA9-006097DF5BD4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDataObjectAsyncCapability
{
    void SetAsyncMode(int doOpAsync);
    void GetAsyncMode(out int isOpAsync);
    void StartOperation(IntPtr reserved);
    void InOperation(out int inAsyncOp);
    void EndOperation(int result, IntPtr reserved, uint effects);
}

internal static class OleNative
{
    public const uint GMEM_MOVEABLE = 0x0002, GMEM_ZEROINIT = 0x0040;

    [DllImport("ole32.dll")]
    public static extern int OleInitialize(IntPtr reserved);

    [DllImport("ole32.dll")]
    public static extern int DoDragDrop(ComDataObject dataObject, IDropSource dropSource, int okEffects, out int effect);

    [DllImport("ole32.dll")]
    public static extern int OleSetClipboard(ComDataObject? dataObject);

    [DllImport("ole32.dll")]
    public static extern int OleIsCurrentClipboard(ComDataObject dataObject);

    [DllImport("ole32.dll")]
    public static extern void ReleaseStgMedium(ref STGMEDIUM medium);

    [DllImport("shell32.dll")]
    public static extern int SHCreateStdEnumFmtEtc(uint count, [In] FORMATETC[] formats, out IEnumFORMATETC enumerator);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern IntPtr GlobalLock(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GlobalUnlock(IntPtr handle);
}
