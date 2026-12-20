namespace TheVault.Models;

public sealed record VaultNodeDetails(string Path, string Name, string Type, string ParentPath, long Size, string CreatedUtc, string ModifiedUtc, List<VaultPermissionView> DirectPermissions, List<VaultPermissionView> InheritedPermissions, bool CanRead, bool CanWrite, bool CanList, bool CanGrant, bool CanDelete)
{
    /// <summary>The vault enforces signed rights and contents.</summary>
    public bool PermissionsSigned { get; init; }

    /// <summary>What the signatures say about the current content (files).</summary>
    public VaultContentStatus? ContentStatus { get; init; }

    /// <summary>Who wrote the current content (files).</summary>
    public string? WrittenBy { get; init; }

    public string? WrittenByName { get; init; }

    /// <summary>Admins or the owner who confirmed the current content (files), by name.</summary>
    public IReadOnlyList<string> ConfirmedBy { get; init; } = [];
}
