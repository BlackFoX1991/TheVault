using System.Text.Json;

namespace TheVault.Wpf;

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
    /// A <paramref name="preferredFileName"/> (e.g. the file name of a remembered key) is tried first.
    /// </summary>
    public static string? Locate(string? vaultName, string? preferredFileName = null)
    {
        return Locate(vaultName, EnumerateReadyDriveRoots(), TryGetSystemDriveRoot(), preferredFileName);
    }

    /// <summary>True for a path of the form <c>&lt;root&gt;\VAULT_KEYS\…\&lt;file&gt;</c>, i.e. a key this
    /// locator found (and that may move to another drive letter).</summary>
    public static bool IsExternalKeyPath(string path)
    {
        try
        {
            DirectoryInfo? directory = new FileInfo(path).Directory;
            for (int depth = 0; directory is not null && depth < 2; depth++, directory = directory.Parent)
            {
                if (string.Equals(directory.Name, RootFolderName, StringComparison.OrdinalIgnoreCase))
                {
                    return directory.Parent is not null && directory.Parent.Parent is null;
                }
            }
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
        }

        return false;
    }

    /// <summary>Testable core: searches the given drive roots (skipping the system root) for a key
    /// under <c>&lt;root&gt;\VAULT_KEYS\&lt;vaultName&gt;</c>.</summary>
    internal static string? Locate(string? vaultName, IEnumerable<string> driveRoots, string? systemRoot, string? preferredFileName = null)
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
            string? keyFile = TryFindKeyFile(candidateDirectory, preferredFileName);
            if (keyFile is not null)
            {
                return keyFile;
            }
        }

        return null;
    }

    /// <summary>
    /// Fallback for when the vault name is unknown: returns the single key found under
    /// <c>&lt;drive&gt;\VAULT_KEYS\…</c> across all external drives, but only when exactly one candidate
    /// exists. This lets an unambiguous single-vault setup auto-load without knowing the name, while
    /// refusing to guess when several keys are present.
    /// </summary>
    public static string? LocateSingleCandidate()
    {
        return LocateSingleCandidate(EnumerateReadyDriveRoots(), TryGetSystemDriveRoot());
    }

    /// <summary>Testable core for <see cref="LocateSingleCandidate()"/>.</summary>
    internal static string? LocateSingleCandidate(IEnumerable<string> driveRoots, string? systemRoot)
    {
        string? candidate = null;
        foreach (string driveRoot in driveRoots)
        {
            if (systemRoot is not null && string.Equals(driveRoot, systemRoot, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string keysRoot = Path.Combine(driveRoot, RootFolderName);
            foreach (string directory in EnumerateKeyDirectories(keysRoot))
            {
                foreach (string keyFile in GetFallbackKeyFiles(directory))
                {
                    if (candidate is not null)
                    {
                        return null;
                    }

                    candidate = keyFile;
                }
            }
        }

        return candidate;
    }

    private static string[] GetFallbackKeyFiles(string directory)
    {
        try
        {
            return Directory.GetFiles(directory, "*.json").Where(IsKeyContainer).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }

    private static bool IsKeyContainer(string path)
    {
        try
        {
            using FileStream stream = File.OpenRead(path);
            using JsonDocument document = JsonDocument.Parse(stream);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("format", out JsonElement format)
                && format.ValueKind == JsonValueKind.String
                && format.ValueEquals("TheVault.KeyContainer");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }

    /// <summary>The VAULT_KEYS root plus its immediate per-vault subfolders, skipping unreadable drives.</summary>
    private static IEnumerable<string> EnumerateKeyDirectories(string keysRoot)
    {
        try
        {
            if (!Directory.Exists(keysRoot))
            {
                return Array.Empty<string>();
            }

            return Directory.GetDirectories(keysRoot).Prepend(keysRoot);
        }
        catch
        {
            return Array.Empty<string>();
        }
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

    private static string? TryFindKeyFile(string directory, string? preferredFileName = null)
    {
        try
        {
            if (!Directory.Exists(directory))
            {
                return null;
            }

            if (!string.IsNullOrWhiteSpace(preferredFileName) && preferredFileName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0)
            {
                string remembered = Path.Combine(directory, preferredFileName);
                if (File.Exists(remembered))
                {
                    return remembered;
                }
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
