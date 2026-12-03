namespace TheVault.Models;

public sealed record VaultOverview(string VaultPath, string ActorId, string ActorName, string OwnerId, string KeyPath, string Format, int Version, string ContentCompression, string VaultId, string CreatedUtc, int NodeCount, int UserCount, int JournalCount, string? Name = null)
{
    public VaultCryptoProfile CryptoProfile => VaultMetadata.GetCryptoProfile(Version);
}
