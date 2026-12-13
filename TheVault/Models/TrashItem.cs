namespace TheVault.Models;

/// <summary>
/// A deleted file or folder kept for restoring: the removed nodes (with their key slots and ACLs, so
/// nothing has to be re-encrypted) and the histories of the files among them.
/// </summary>
public sealed class TrashItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string OriginalPath { get; set; } = string.Empty;

    public string DeletedUtc { get; set; } = string.Empty;

    public string DeletedBy { get; set; } = string.Empty;

    /// <summary>The deleted node first, then its descendants (as they were, at their original paths).</summary>
    public List<Vfs.VfsNode> Nodes { get; set; } = new();

    public List<FileHistory> Histories { get; set; } = new();
}

/// <summary>Catalog line of a trash item, kept in the index so listing the trash loads no item.</summary>
public sealed class TrashSummary
{
    public string Id { get; set; } = string.Empty;

    public string OriginalPath { get; set; } = string.Empty;

    public string Type { get; set; } = "file";

    public string DeletedUtc { get; set; } = string.Empty;

    public string DeletedBy { get; set; } = string.Empty;

    public int ItemCount { get; set; }

    public long TotalSize { get; set; }
}

/// <summary>A trash entry as a caller sees it.</summary>
public sealed record VaultTrashEntry(string Id, string OriginalPath, string Name, string Type, string DeletedUtc, string DeletedBy,
    string DeletedByName, int ItemCount, long TotalSize, bool CanRestore, bool CanPurge);
