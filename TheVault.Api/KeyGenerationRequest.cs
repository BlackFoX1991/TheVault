namespace TheVault.Api;

public sealed record KeyGenerationRequest(string KeyPath, string Password, int Bits = 3072);
