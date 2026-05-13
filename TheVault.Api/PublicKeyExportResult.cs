namespace TheVault.Api;

public sealed record PublicKeyExportResult(string OutputPath, string KeyId, string PublicPem, IReadOnlyList<string> Messages);
