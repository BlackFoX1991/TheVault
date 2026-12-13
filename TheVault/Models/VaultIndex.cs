namespace TheVault.Models;

public sealed class VaultIndex
{
    /// <summary>
    /// Segmented node index. Not serialized into <c>index.enc</c> (nodes live in per-directory
    /// segment files); assigned after the index is loaded/created with the vault's crypto context.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public VaultNodeStore Nodes { get; set; } = null!;

    /// <summary>SHA-256 of the index plaintext as it is on disk; an unchanged index is not rewritten.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    internal byte[]? PersistedHash { get; set; }

    public Dictionary<string, UserEntry> Users { get; set; } = new Dictionary<string, UserEntry>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Earlier versions of files, keyed by node id (records beside the index, not in it).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    internal VaultRecordStore<FileHistory> History { get; set; } = null!;

    /// <summary>Deleted items, keyed by trash id (records beside the index).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    internal VaultRecordStore<TrashItem> TrashItems { get; set; } = null!;

    /// <summary>Catalog of <see cref="TrashItems"/>, so listing the trash loads no item.</summary>
    public List<TrashSummary> Trash { get; set; } = new();

    /// <summary>The owner's retention policy; <c>null</c> means the defaults.</summary>
    public SignedRetentionPolicy? Retention { get; set; }
}
