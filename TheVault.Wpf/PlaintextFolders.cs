using System.Security.AccessControl;
using System.Security.Principal;

namespace TheVault.Wpf;

/// <summary>
/// Folders that hold decrypted files (working copies for external apps, workspaces): created so that only
/// the current Windows user can open them and Windows Search does not index them, and wiped by
/// overwriting each file before deleting it. Overwriting cannot guarantee that an SSD or a file system
/// snapshot keeps no old copy; it removes the plain file contents from the normal file system view.
/// </summary>
internal static class PlaintextFolders
{
    /// <summary>Creates <paramref name="path"/> (and missing parents) with an ACL that grants only the current
    /// user, owned explicitly by that user (an elevated process would otherwise give it to Administrators).</summary>
    public static void CreateProtectedDirectory(string path)
    {
        using WindowsIdentity user = WindowsIdentity.GetCurrent();
        SecurityIdentifier sid = user.User ?? throw new InvalidOperationException(T("WindowsAccountUnavailable"));
        var security = new DirectorySecurity();
        security.SetOwner(sid);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        string? parent = Path.GetDirectoryName(path);
        if (parent is not null)
            Directory.CreateDirectory(parent);
        new DirectoryInfo(path).Create(security);
        MarkNotIndexed(path);
    }

    /// <summary>Keeps Windows Search away from the folder; new files inside inherit the attribute.</summary>
    public static void MarkNotIndexed(string path)
    {
        try
        {
            File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.NotContentIndexed);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Whether <paramref name="path"/> is owned by the current user and not a link.</summary>
    public static bool IsOwnFolder(string path)
    {
        try
        {
            var info = new DirectoryInfo(path);
            if (!info.Exists || info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                return false;
            using WindowsIdentity user = WindowsIdentity.GetCurrent();
            return info.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) == user.User;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Overwrites a file with zeros and deletes it. Links are deleted without following them.</summary>
    public static void WipeFile(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists)
            return;
        if (info.Attributes.HasFlag(FileAttributes.ReadOnly))
            info.Attributes &= ~FileAttributes.ReadOnly;
        if (!info.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            using FileStream stream = File.Open(path, FileMode.Open, FileAccess.Write, FileShare.None);
            byte[] zeros = new byte[81920];
            long remaining = stream.Length;
            while (remaining > 0)
            {
                int count = (int)Math.Min(remaining, zeros.Length);
                stream.Write(zeros, 0, count);
                remaining -= count;
            }
            stream.Flush(flushToDisk: true);
        }
        File.Delete(path);
    }

    /// <summary>
    /// Wipes every file below <paramref name="path"/> and removes the folders. Linked folders are unlinked,
    /// never entered. Refuses anything outside <paramref name="allowedRoot"/>. Returns the files it could not
    /// wipe (still open in a program).
    /// </summary>
    public static IReadOnlyList<string> WipeDirectory(string path, string allowedRoot)
    {
        string full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
        string root = Path.GetFullPath(allowedRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Refusing to wipe a folder outside " + root);

        var busy = new List<string>();
        Wipe(new DirectoryInfo(full), busy);
        return busy;
    }

    private static void Wipe(DirectoryInfo directory, List<string> busy)
    {
        if (!directory.Exists)
            return;
        if (directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            directory.Delete();
            return;
        }
        foreach (FileSystemInfo child in directory.EnumerateFileSystemInfos().ToList())
        {
            try
            {
                if (child is DirectoryInfo folder)
                    Wipe(folder, busy);
                else
                    WipeFile(child.FullName);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                busy.Add(child.FullName);
            }
        }
        try
        {
            if (directory.Attributes.HasFlag(FileAttributes.ReadOnly))
                directory.Attributes &= ~FileAttributes.ReadOnly;
            directory.Delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not empty: something inside is still open.
        }
    }

    /// <summary>A reason not to keep plaintext at <paramref name="path"/>: a folder synced to the cloud, a network
    /// share or a removable drive. <c>null</c> when none applies.</summary>
    public static string? LocationWarning(string path)
    {
        string full = Path.GetFullPath(path);
        foreach (string variable in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
        {
            if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } cloud &&
                full.StartsWith(Path.GetFullPath(cloud).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                return T("WorkspaceLocationCloud");
        }
        if (full.StartsWith(@"\\", StringComparison.Ordinal))
            return T("WorkspaceLocationNetwork");
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(full)!);
            if (drive.DriveType == DriveType.Network)
                return T("WorkspaceLocationNetwork");
            if (drive.DriveType == DriveType.Removable)
                return T("WorkspaceLocationRemovable");
        }
        catch (ArgumentException) { }
        return null;
    }
}
