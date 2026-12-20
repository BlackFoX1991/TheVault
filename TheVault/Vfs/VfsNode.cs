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

    /// <summary>Signatures of the folder grants in <see cref="Acl"/>, keyed like it (folders).</summary>
    public Dictionary<string, Models.GrantSignature>? AclGrants { get; set; }

    /// <summary>Who created this node, when the node was created with signatures. Together with
    /// <see cref="CreatorNonce"/> it determines <see cref="Id"/>, so nobody can claim afterwards to have
    /// created an existing node without changing its id (which breaks every other signature bound to it).</summary>
    public string? CreatedBy { get; set; }

    public string? CreatorNonce { get; set; }

    /// <summary>SHA-256 (lower-case hex) of the current object file, as written (files).</summary>
    public string? ObjectSha256 { get; set; }

    /// <summary>The writer's signature (<see cref="ModifiedBy"/>) of the content statement (files).</summary>
    public string? ContentSignature { get; set; }

    /// <summary>Admins or the owner who confirmed the current content (files).</summary>
    public List<Models.ContentEndorsement>? ContentEndorsements { get; set; }
}
