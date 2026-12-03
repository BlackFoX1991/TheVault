namespace TheVault.Api;

public sealed record InitializeVaultRequest(string VaultPath, string VaultPassword, string? KeyPath = null, string? KeyPassword = null, bool Force = false, bool Compress = false, string? Name = null, int? ArgonMemoryKiB = null, int? ArgonIterations = null, int? ArgonParallelism = null)
{
    public VaultCryptoProfile? Profile { get; init; }
}
