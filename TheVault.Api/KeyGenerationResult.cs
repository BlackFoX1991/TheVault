namespace TheVault.Api;

public sealed record KeyGenerationResult(string KeyPath, string PublicKeyPath, string KeyId, IReadOnlyList<string> Messages);
