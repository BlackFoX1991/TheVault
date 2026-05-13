namespace TheVault.Api;

public sealed record PublicKeyExportRequest(string KeyPath, string Password, string? OutputPath = null);
