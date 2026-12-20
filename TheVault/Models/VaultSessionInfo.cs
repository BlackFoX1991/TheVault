namespace TheVault.Models;

public sealed record VaultSessionInfo(string VaultPath, string ActorId, string ActorName, string OwnerId, string KeyPath)
{
    /// <summary>The vault enforces signed rights and contents.</summary>
    public bool PermissionsSigned { get; init; }
}
