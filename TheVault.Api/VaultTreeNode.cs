namespace TheVault.Api;

public sealed record VaultTreeNode(string Path, string Name, string Type, long Size, string ModifiedUtc, IReadOnlyList<VaultTreeNode> Children);
