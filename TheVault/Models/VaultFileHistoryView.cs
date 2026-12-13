namespace TheVault.Models;

/// <summary>A file's current content and its earlier versions, newest first.</summary>
public sealed record VaultFileHistoryView(string Path, long CurrentSize, string CurrentWrittenUtc, string? CurrentWrittenBy,
    string? CurrentWrittenByName, IReadOnlyList<VaultVersionView> Versions);

/// <param name="Number">1 is the version before the current content, 2 the one before that …</param>
/// <param name="CanRead">Whether the caller's key can decrypt this version.</param>
public sealed record VaultVersionView(int Number, string WrittenUtc, string? WrittenBy, string? WrittenByName, long Size, bool CanRead);
