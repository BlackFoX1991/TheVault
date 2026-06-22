using System.Runtime.InteropServices;

namespace TheVault.WinForms;

/// <summary>
/// Thin wrapper around the Windows shell "Open with…" picker (<c>SHOpenWithDialog</c>), so a vault file
/// exported to a temporary location can be opened with a user-chosen program.
/// </summary>
internal static class NativeOpenWith
{
    /// <summary>HRESULT for a user-cancelled dialog (<c>HRESULT_FROM_WIN32(ERROR_CANCELLED)</c>).</summary>
    private const int CancelledHResult = unchecked((int)0x800704C7);

    /// <summary>Shows the Windows "Open with…" dialog for <paramref name="filePath"/> and launches the
    /// chosen program. Returns <c>false</c> when the user cancels the picker.</summary>
    public static bool Show(IWin32Window owner, string filePath)
    {
        OpenAsInfo info = new OpenAsInfo
        {
            FilePath = filePath,
            FileClass = null,
            Flags = OpenAsInfoFlags.Exec | OpenAsInfoFlags.AllowRegistration,
        };

        int hr = SHOpenWithDialog(owner?.Handle ?? IntPtr.Zero, ref info);
        if (hr == 0)
        {
            return true;
        }

        if (hr == CancelledHResult)
        {
            return false;
        }

        Marshal.ThrowExceptionForHR(hr);
        return false;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHOpenWithDialog(IntPtr hwndParent, ref OpenAsInfo info);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OpenAsInfo
    {
        [MarshalAs(UnmanagedType.LPWStr)]
        public string FilePath;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string? FileClass;

        [MarshalAs(UnmanagedType.I4)]
        public OpenAsInfoFlags Flags;
    }

    [Flags]
    private enum OpenAsInfoFlags
    {
        AllowRegistration = 0x00000001,
        RegisterExtension = 0x00000002,
        Exec = 0x00000004,
        ForceRegistration = 0x00000008,
        HideRegistration = 0x00000020,
        UrlProtocol = 0x00000040,
        FileIsUri = 0x00000080,
    }
}
