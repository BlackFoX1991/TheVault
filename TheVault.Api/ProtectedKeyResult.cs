namespace TheVault.Api;

public sealed record ProtectedKeyResult(string KeyPath, string PublicKeyPath, IReadOnlyList<string> Messages);
