using System.Globalization;

namespace TheVault.Api;

/// <summary>One file or folder handed to another program, at a path relative to the drop target.</summary>
/// <param name="RelativePath">Windows-safe relative path, segments separated by <c>/</c>.</param>
public sealed record VaultExportItem(string VaultPath, string RelativePath, bool IsDirectory, long Size, DateTimeOffset? ModifiedUtc)
{
    /// <summary>The relative path with backslashes, as the Windows shell expects it.</summary>
    public string WindowsPath => RelativePath.Replace('/', '\\');
}

/// <summary>
/// Expands a selection of vault entries (files and folders) into the flat list a drop target needs: every
/// folder and every readable file below the selection, parents before their children, with names that are
/// valid and unique on Windows. Files the caller may not read, folders it may not list and paths that are
/// too long for the shell are left out and counted.
/// </summary>
public sealed class VaultExportPlan
{
    /// <summary>The shell's limit for a relative path in a file descriptor (MAX_PATH minus the terminator).</summary>
    public const int MaxRelativePathLength = 259;

    private static readonly char[] InvalidChars = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];
    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    private VaultExportPlan(IReadOnlyList<VaultExportItem> items, int skippedUnreadable, int skippedTooLong)
    {
        Items = items;
        SkippedUnreadable = skippedUnreadable;
        SkippedTooLong = skippedTooLong;
    }

    public IReadOnlyList<VaultExportItem> Items { get; }

    /// <summary>Files without the read right and folders without the list right.</summary>
    public int SkippedUnreadable { get; }

    /// <summary>Entries whose relative path exceeds <see cref="MaxRelativePathLength"/>.</summary>
    public int SkippedTooLong { get; }

    public long TotalBytes => Items.Where(item => !item.IsDirectory).Sum(item => item.Size);

    public static async Task<VaultExportPlan> CreateAsync(IVaultClient client, IEnumerable<VaultEntryView> selection,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(selection);

        var items = new List<VaultExportItem>();
        int unreadable = 0, tooLong = 0;
        var topNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(string vaultPath, string relative, bool directory, long size, string modified)
        {
            if (relative.Length > MaxRelativePathLength)
            {
                tooLong++;
                return;
            }
            items.Add(new VaultExportItem(vaultPath, relative, directory, directory ? 0 : size, ParseTime(modified)));
        }

        foreach (VaultEntryView entry in selection)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool directory = entry.Type == "dir";
            if (directory ? !entry.CanList : !entry.CanRead)
            {
                unreadable++;
                continue;
            }

            string top = Unique(SafeName(entry.Name), topNames);
            if (!directory)
            {
                Add(entry.Path, top, false, entry.Size, entry.ModifiedUtc);
                continue;
            }

            Add(entry.Path, top, true, 0, entry.ModifiedUtc);
            VaultSnapshot snapshot = await client.GetSnapshotAsync(entry.Path, cancellationToken);
            // Relative paths of the folders already placed, so children land under their (renamed) parent.
            var placed = new Dictionary<string, string>(StringComparer.Ordinal) { [snapshot.RootPath] = top };
            var namesPerFolder = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            foreach (VaultSnapshotEntry child in snapshot.Entries)
            {
                if (child.Path == snapshot.RootPath)
                    continue;
                string parent = VfsPath.ParentOf(child.Path);
                if (!placed.TryGetValue(parent, out string? parentRelative))
                    continue; // the parent was left out, so is everything below it
                if (child.IsDirectory ? !child.CanList : !child.CanRead)
                {
                    unreadable++;
                    continue;
                }

                if (!namesPerFolder.TryGetValue(parent, out HashSet<string>? siblings))
                    namesPerFolder[parent] = siblings = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                string relative = parentRelative + "/" + Unique(SafeName(child.Name), siblings);
                if (relative.Length > MaxRelativePathLength)
                {
                    tooLong++;
                    continue;
                }
                if (child.IsDirectory)
                    placed[child.Path] = relative;
                Add(child.Path, relative, child.IsDirectory, child.Size, child.ModifiedUtc);
            }
        }

        return new VaultExportPlan(items, unreadable, tooLong);
    }

    /// <summary>A file name Windows accepts: invalid and control characters become <c>_</c>, trailing dots and
    /// spaces are dropped, and device names (<c>CON</c>, <c>NUL.txt</c> …) get a leading <c>_</c>.</summary>
    public static string SafeName(string name)
    {
        var builder = new StringBuilder(name.Length);
        foreach (char c in name)
            builder.Append(c < 32 || Array.IndexOf(InvalidChars, c) >= 0 ? '_' : c);
        string safe = builder.ToString().TrimEnd(' ', '.');
        if (safe.Length == 0)
            return "_";
        int dot = safe.IndexOf('.');
        string stem = dot < 0 ? safe : safe[..dot];
        return ReservedNames.Contains(stem.TrimEnd(' ')) ? "_" + safe : safe;
    }

    private static string Unique(string name, HashSet<string> taken)
    {
        if (taken.Add(name))
            return name;
        string stem = Path.GetFileNameWithoutExtension(name), extension = Path.GetExtension(name);
        for (int number = 2; ; number++)
        {
            string candidate = $"{stem} ({number}){extension}";
            if (taken.Add(candidate))
                return candidate;
        }
    }

    private static DateTimeOffset? ParseTime(string value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset time) ? time : null;
}
