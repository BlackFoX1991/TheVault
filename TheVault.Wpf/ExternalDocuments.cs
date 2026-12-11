using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Windows.Interop;
using System.Windows.Threading;

namespace TheVault.Wpf;

internal sealed class ExternalDocuments : IDisposable
{
    private const string FolderPrefix = "TheVault.Wpf-";

    // Held open (delete-on-close) while a copy is tracked, so a scan by another running instance can tell
    // a live working copy from one left behind by a crash.
    private const string InUseMarker = ".inuse";

    private readonly MainWindow _window;
    private readonly DispatcherTimer _timer;
    private readonly List<OpenDocument> _documents = new();
    private bool _disposed;
    private bool _reviewing;

    public ExternalDocuments(MainWindow window)
    {
        _window = window;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += async (_, _) => await ReviewPendingAsync();
    }

    public async Task OpenAsync(VaultSessionContext origin, ExplorerEntry entry, bool usePicker,
        VaultExecutionOptions options, Action onDecrypted)
    {
        string directory = Path.Combine(Path.GetTempPath(), $"{FolderPrefix}{Guid.NewGuid():N}");
        string path = Path.Combine(directory, MainWindow.SafeFileName(entry.Source.Name));
        OpenDocument? document = null;
        FileStream? inUse = null;
        try
        {
            using WindowsIdentity user = WindowsIdentity.GetCurrent();
            SecurityIdentifier sid = user.User ?? throw new InvalidOperationException(T("WindowsAccountUnavailable"));
            var security = new DirectorySecurity();
            // Explicit owner: an elevated process would otherwise give the folder to the Administrators
            // group, and the leftover scan (which only reports folders the user owns) would miss it.
            security.SetOwner(sid);
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            security.AddAccessRule(new FileSystemAccessRule(
                sid,
                FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(directory).Create(security);
            inUse = new FileStream(Path.Combine(directory, InUseMarker), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);

            await Task.Run(() => origin.Client.ExportManyAsync([new VaultExportRequest(entry.Path, path)], options), options.CancellationToken);
            onDecrypted();
            byte[] baseline = await Task.Run(() => ReadHash(path), options.CancellationToken);
            if (!_window.IsCurrentSession(origin.Overview.VaultId, origin.SessionInfo.ActorId))
            {
                inUse.Dispose();
                DeleteCopy(path);
                return;
            }
            document = new OpenDocument(origin.Overview.VaultId, origin.SessionInfo.ActorId, entry, path, baseline) { InUse = inUse };
            inUse = null;
            StartWatching(document);
            _documents.Add(document);
            if (usePicker)
            {
                if (!NativeOpenWith.Show(new WindowInteropHelper(_window).EnsureHandle(), path))
                    Remove(document, wipe: true);
            }
            else
            {
                using Process? process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
        }
        catch
        {
            inUse?.Dispose();
            if (document is not null)
                Remove(document, wipe: true);
            else
                DeleteCopy(path);
            throw;
        }
    }

    /// <summary>
    /// The session locked: unchanged working copies are wiped now; changed ones stay (with their tracking)
    /// so the re-import is offered after unlocking. A copy the editor still holds open is left for the
    /// next lock or exit.
    /// </summary>
    public void OnLocked()
    {
        foreach (OpenDocument document in _documents.ToArray())
        {
            switch (Probe(document))
            {
                case CopyState.Unchanged:
                case CopyState.Missing:
                    Remove(document, wipe: true);
                    break;
                case CopyState.Changed:
                    document.CheckAfter = DateTime.UtcNow; // offered for re-import once unlocked
                    break;
            }
        }
    }

    private enum CopyState { Unchanged, Changed, Missing, Unreadable }

    private static CopyState Probe(OpenDocument document)
    {
        try
        {
            return ReadHash(document.Path).AsSpan().SequenceEqual(document.Baseline) ? CopyState.Unchanged : CopyState.Changed;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return CopyState.Missing;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return CopyState.Unreadable;
        }
    }

    /// <summary>
    /// Working-copy folders in %TEMP% that no running instance tracks: left behind by a crash, by an exit
    /// with unsaved changes, or by an editor that kept a file open. Only plain folders owned by the current
    /// Windows user are reported.
    /// </summary>
    public static IReadOnlyList<string> FindLeftoverFolders()
    {
        List<string> result = new();
        using WindowsIdentity user = WindowsIdentity.GetCurrent();
        foreach (string directory in Directory.EnumerateDirectories(Path.GetTempPath(), FolderPrefix + "*"))
        {
            try
            {
                var info = new DirectoryInfo(directory);
                if (info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) != user.User)
                    continue;
                if (IsInUse(directory))
                    continue;
                result.Add(directory);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Not ours to inspect.
            }
        }

        return result;
    }

    private static bool IsInUse(string directory)
    {
        string marker = Path.Combine(directory, InUseMarker);
        if (!File.Exists(marker))
            return false;
        try
        {
            // A live instance holds the marker open without sharing; a crashed one's marker is gone (delete on close).
            using FileStream probe = new FileStream(marker, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }

    /// <summary>Overwrites and deletes every file of a leftover folder, then the folder.</summary>
    public static void WipeLeftoverFolder(string directory)
    {
        if (!Path.GetFileName(directory).StartsWith(FolderPrefix, StringComparison.Ordinal)
            || File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint))
            return;
        foreach (string file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
            DeleteCopy(file);
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Still in use by an editor: reported again at the next start.
        }
    }

    private void StartWatching(OpenDocument document)
    {
        var watcher = new FileSystemWatcher(Path.GetDirectoryName(document.Path)!, Path.GetFileName(document.Path))
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size
        };
        void Changed(object sender, FileSystemEventArgs e)
        {
            _ = _window.Dispatcher.InvokeAsync(() =>
            {
                if (!_disposed && _documents.Contains(document))
                {
                    document.CheckAfter = DateTime.UtcNow.AddMilliseconds(1200);
                    Resume();
                }
            });
        }
        watcher.Created += Changed;
        watcher.Changed += Changed;
        watcher.Renamed += Changed;
        document.Watcher = watcher;
        watcher.EnableRaisingEvents = true;
    }

    public void Resume()
    {
        if (!_disposed && _documents.Any(document => document.CheckAfter.HasValue))
            _timer.Start();
    }

    private async Task ReviewPendingAsync()
    {
        if (_disposed || _reviewing || !_window.CanReviewExternalEdits)
            return;

        _reviewing = true;
        try
        {
            foreach (OpenDocument document in _documents.ToArray())
            {
                if (document.CheckAfter is not DateTime due || due > DateTime.UtcNow)
                    continue;

                byte[] current;
                try
                {
                    current = await Task.Run(() => ReadHash(document.Path));
                }
                catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
                {
                    // Replacement saves send another notification when the new file arrives.
                    if (document.CheckAfter == due)
                        document.CheckAfter = null;
                    continue;
                }
                catch (IOException)
                {
                    if (document.CheckAfter == due)
                        document.CheckAfter = DateTime.UtcNow.AddSeconds(1);
                    continue;
                }
                catch (UnauthorizedAccessException)
                {
                    if (document.CheckAfter == due)
                        document.CheckAfter = null;
                    continue;
                }

                if (_disposed || !_window.CanReviewExternalEdits)
                    break;
                if (document.CheckAfter != due)
                    continue;

                document.CheckAfter = null;
                if (current.AsSpan().SequenceEqual(document.Baseline))
                    continue;

                Remove(document, wipe: false);
                bool canReimport = _window.IsCurrentSession(document.VaultId, document.ActorId) && document.Entry.Source.CanWrite;
                if (canReimport && ExplorerDialog.Message(_window, T("ExternalFileChanged"),
                    T("ExternalReimportConfirm", document.Entry.Source.Name), T("Apply"), warning: true) &&
                    await _window.ReimportExternalAsync(document.VaultId, document.ActorId, document.Entry, document.Path))
                {
                    DeleteCopy(document.Path);
                }
                else
                {
                    ExplorerDialog.Message(_window, T("ExternalWorkingCopy"),
                        T("ExternalWorkingCopyLocation", Environment.NewLine, document.Path));
                }
            }
        }
        finally
        {
            _reviewing = false;
            if (!_documents.Any(document => document.CheckAfter.HasValue))
                _timer.Stop();
        }
    }

    private static byte[] ReadHash(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new UnauthorizedAccessException(T("ExternalCopyRedirected"));
        using FileStream stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
        return SHA256.HashData(stream);
    }

    private void Remove(OpenDocument document, bool wipe)
    {
        document.Watcher?.Dispose();
        document.InUse?.Dispose();
        _documents.Remove(document);
        if (wipe)
            DeleteCopy(document.Path);
    }

    private static void DeleteCopy(string path)
    {
        string directory = Path.GetDirectoryName(path)!;
        try
        {
            if (!Directory.Exists(directory) || File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint))
                return;
            if (File.Exists(path))
            {
                if (!File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                {
                    using FileStream stream = File.Open(path, FileMode.Open, FileAccess.Write, FileShare.None);
                    byte[] zeros = new byte[81920];
                    long bytes = stream.Length;
                    while (bytes > 0)
                    {
                        int count = (int)Math.Min(bytes, zeros.Length);
                        stream.Write(zeros, 0, count);
                        bytes -= count;
                    }
                    stream.Flush(flushToDisk: true);
                }
                File.Delete(path);
            }
            if (!Directory.EnumerateFileSystemEntries(directory).Any())
                Directory.Delete(directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An external editor may still have the file open.
        }
    }

    /// <summary>Exit: unchanged copies are wiped; changed ones are kept (reported at the next start) so
    /// edits that were not re-imported yet are not lost.</summary>
    public void Dispose()
    {
        _disposed = true;
        _timer.Stop();
        foreach (OpenDocument document in _documents.ToArray())
            Remove(document, wipe: Probe(document) is CopyState.Unchanged or CopyState.Missing);
    }

    private sealed record OpenDocument(string VaultId, string ActorId, ExplorerEntry Entry, string Path, byte[] Baseline)
    {
        public FileSystemWatcher? Watcher { get; set; }
        public FileStream? InUse { get; set; }
        public DateTime? CheckAfter { get; set; }
    }
}
