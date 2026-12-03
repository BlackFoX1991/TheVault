namespace TheVault.Api;

public sealed record KeyGenerationRequest(string KeyPath, string Password, int Bits = 3072)
{
    public VaultCryptoProfile Profile { get; init; } = VaultCryptoProfile.Rsa;
}
