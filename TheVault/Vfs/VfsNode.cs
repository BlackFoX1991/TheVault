namespace TheVault.Vfs;

public sealed class VfsNode
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Type { get; set; } = "file";

    public string Name { get; set; } = string.Empty;

    public string Path { get; set; } = "/";

    public string ParentPath { get; set; } = "/";

    public string? ObjectName { get; set; }

    public string? ObjectBindingId { get; set; }

    public long Size { get; set; }

    public string CreatedUtc { get; set; } = DateTimeOffset.UtcNow.ToString("O");

    public string ModifiedUtc { get; set; } = DateTimeOffset.UtcNow.ToString("O");

    /// <summary>Who wrote the current content (files), when known.</summary>
    public string? ModifiedBy { get; set; }

    /// <summary>When the current content was written (files). Unlike <see cref="ModifiedUtc"/> it does not
    /// move on permission changes; it decides whether a save starts a new version.</summary>
    public string? WrittenUtc { get; set; }

    public Dictionary<string, KeySlot> KeySlots { get; set; } = new Dictionary<string, KeySlot>(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, List<string>> Acl { get; set; } = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
}
