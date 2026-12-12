namespace TheVault.Models;

/// <summary>
/// A directory subtree as one consistent view, read under a single lock: every entry the caller may see,
/// with the caller's rights and a revision. Directories the caller may not list appear as entries, but
/// their content does not.
/// </summary>
public sealed record VaultSnapshot(string RootPath, IReadOnlyList<VaultSnapshotEntry> Entries);

/// <param name="Revision">Opaque version of the entry. It changes whenever the file is written (every
/// write stores a new object); it stays the same when the file is moved, renamed or shared.</param>
public sealed record VaultSnapshotEntry(
    string Path,
    string Name,
    string Type,
    long Size,
    string ModifiedUtc,
    string Revision,
    bool CanRead,
    bool CanWrite,
    bool CanList,
    bool CanCreate,
    bool CanDelete)
{
    public bool IsDirectory => Type == "dir";
}
