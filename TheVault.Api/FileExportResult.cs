namespace TheVault.Api;

public sealed record FileExportResult(string VirtualPath, string OutputPath, IReadOnlyList<string> Messages);
