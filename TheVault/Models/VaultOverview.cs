namespace TheVault.Models;

/// <param name="TrashCount">Trash entries the caller may see.</param>
/// <param name="TrashDays">How long deleted items stay in the trash; 0 means deleting is permanent.</param>
public sealed record VaultOverview(string VaultPath, string ActorId, string ActorName, string OwnerId, string KeyPath, string Format, int Version, string ContentCompression, string VaultId, string CreatedUtc, int NodeCount, int UserCount, int JournalCount, string? Name = null,
    int TrashCount = 0, int TrashDays = 30)
{
    public VaultCryptoProfile CryptoProfile => VaultMetadata.GetCryptoProfile(Version);
}
