namespace TheVault.WinForms;

/// <summary>
/// Locates a vault's private key on external drives. When a vault opts in, the key is expected under
/// <c>&lt;drive&gt;\VAULT_KEYS\&lt;vaultName&gt;</c> on any ready drive except the system drive (so USB
/// sticks and external HDDs are covered). The first matching key file wins.
/// </summary>
internal static class ExternalKeyLocator
{
    public const string RootFolderName = "VAULT_KEYS";

    private const string PreferredKeyFileName = "owner.key.json";

    /// <summary>
    /// Returns the full path to the private key found on an external drive for the given vault name,
    /// or <c>null</c> if none is found (then the caller falls back to the configured/default key).
    /// </summary>
    public static string? Locate(string? vaultName)
    {
        return Locate(vaultName, EnumerateReadyDriveRoots(), TryGetSystemDriveRoot());
    }

    /// <summary>Testable core: searches the given drive roots (skipping the system root) for a key
    /// under <c>&lt;root&gt;\VAULT_KEYS\&lt;vaultName&gt;</c>.</summary>
    internal static string? Locate(string? vaultName, IEnumerable<string> driveRoots, string? systemRoot)
    {
        if (string.IsNullOrWhiteSpace(vaultName))
        {
            return null;
        }

        string subfolder = vaultName.Trim();
        foreach (string driveRoot in driveRoots)
        {
            if (systemRoot is not null && string.Equals(driveRoot, systemRoot, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string candidateDirectory = Path.Combine(driveRoot, RootFolderName, subfolder);
            string? keyFile = TryFindKeyFile(candidateDirectory);
            if (keyFile is not null)
            {
                return keyFile;
            }
        }

        return null;
    }

    /// <summary>
    /// Picks where a brand-new vault's owner key should be written when external-key storage is enabled:
    /// <c>&lt;firstReadyNonSystemRoot&gt;\VAULT_KEYS\&lt;vaultName&gt;\owner.key.json</c>. Returns <c>null</c>
    /// when no external (non-system) drive is ready or no name is given, so the caller can fail loudly
    /// instead of silently writing the secret key to the local vault folder.
    /// </summary>
    public static string? ResolveCreationKeyPath(string? vaultName)
    {
        return ResolveCreationKeyPath(vaultName, EnumerateReadyDriveRoots(), TryGetSystemDriveRoot());
    }

    /// <summary>Testable core for <see cref="ResolveCreationKeyPath(string?)"/>.</summary>
    internal static string? ResolveCreationKeyPath(string? vaultName, IEnumerable<string> driveRoots, string? systemRoot)
    {
        if (string.IsNullOrWhiteSpace(vaultName))
        {
            return null;
        }

        string subfolder = vaultName.Trim();
        foreach (string driveRoot in driveRoots)
        {
            if (systemRoot is not null && string.Equals(driveRoot, systemRoot, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            return Path.Combine(driveRoot, RootFolderName, subfolder, PreferredKeyFileName);
        }

        return null;
    }

    private static IEnumerable<string> EnumerateReadyDriveRoots()
    {
        return EnumerateReadyDrives().Select(drive => drive.RootDirectory.FullName);
    }

    private static IEnumerable<DriveInfo> EnumerateReadyDrives()
    {
        DriveInfo[] drives;
        try
        {
            drives = DriveInfo.GetDrives();
        }
        catch
        {
            yield break;
        }

        foreach (DriveInfo drive in drives)
        {
            bool ready;
            try
            {
                ready = drive.IsReady;
            }
            catch
            {
                ready = false;
            }

            if (ready)
            {
                yield return drive;
            }
        }
    }

    private static string? TryFindKeyFile(string directory)
    {
        try
        {
            if (!Directory.Exists(directory))
            {
                return null;
            }

            string preferred = Path.Combine(directory, PreferredKeyFileName);
            if (File.Exists(preferred))
            {
                return preferred;
            }

            return Directory.EnumerateFiles(directory, "*.key.json").FirstOrDefault()
                ?? Directory.EnumerateFiles(directory, "*.json").FirstOrDefault();
        }
        catch
        {
            // An unreadable drive/folder is treated as "no key here".
            return null;
        }
    }

    private static string? TryGetSystemDriveRoot()
    {
        try
        {
            return Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        }
        catch
        {
            return null;
        }
    }
}
