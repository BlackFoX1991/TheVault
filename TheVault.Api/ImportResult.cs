namespace TheVault.Api;

public sealed record ImportResult(string SourcePath, string RequestedPath, string ResolvedPath, bool IsDirectory, VaultNodeDetails ImportedNode, IReadOnlyList<string> Messages);
