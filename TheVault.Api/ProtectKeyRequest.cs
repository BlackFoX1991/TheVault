namespace TheVault.Api;

public sealed record ProtectKeyRequest(string SourcePrivateKeyPath, string OutputKeyPath, string Password);
