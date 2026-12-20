namespace TheVault.Models;

/// <summary>A file's current content and its earlier versions, newest first.</summary>
public sealed record VaultFileHistoryView(string Path, long CurrentSize, string CurrentWrittenUtc, string? CurrentWrittenBy,
    string? CurrentWrittenByName, IReadOnlyList<VaultVersionView> Versions)
{
    /// <summary>What the signatures say about the current content.</summary>
    public VaultContentStatus CurrentContentStatus { get; init; }

    /// <summary>The vault enforces signed rights and contents.</summary>
    public bool PermissionsSigned { get; init; }
}

/// <param name="Number">1 is the version before the current content, 2 the one before that …</param>
/// <param name="CanRead">Whether the caller's key can decrypt this version.</param>
public sealed record VaultVersionView(int Number, string WrittenUtc, string? WrittenBy, string? WrittenByName, long Size, bool CanRead)
{
    /// <summary>What the signatures say about this version.</summary>
    public VaultContentStatus ContentStatus { get; init; }
}
