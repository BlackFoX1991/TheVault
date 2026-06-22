namespace TheVault.Models;

/// <summary>Aggregated size and item count of a directory subtree, computed from the in-memory node
/// index in a single pass (no per-directory context reload).</summary>
public sealed record VaultDirectoryStats(long TotalSize, long ItemCount);
