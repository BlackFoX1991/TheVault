namespace TheVault.Models;

/// <param name="TrashCount">Trash entries the caller may see.</param>
/// <param name="TrashDays">How long deleted items stay in the trash; 0 means deleting is permanent.</param>
/// <param name="Generation">The vault's state generation (it grows with every committed change).</param>
/// <param name="MetadataMac">The MAC of the <c>vault.json</c> this overview was read from.</param>
public sealed record VaultOverview(string VaultPath, string ActorId, string ActorName, string OwnerId, string KeyPath, string Format, int Version, string ContentCompression, string VaultId, string CreatedUtc, int NodeCount, int UserCount, int JournalCount, string? Name = null,
    int TrashCount = 0, int TrashDays = 30, long Generation = 0, string? MetadataMac = null)
{
    /// <summary>The state this overview was read from, for recording it in a backup.</summary>
    public VaultStateStamp? StateStamp => MetadataMac is null ? null : new VaultStateStamp(Generation, MetadataMac);

    public VaultCryptoProfile CryptoProfile => VaultMetadata.GetCryptoProfile(Version);

    /// <summary>The vault enforces signed rights and contents.</summary>
    public bool PermissionsSigned { get; init; }
}
