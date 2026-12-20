namespace TheVault.Models;

public sealed record VaultEntryView(string Path, string Name, string Type, long Size, string ModifiedUtc, bool CanRead, bool CanWrite, bool CanList, bool CanGrant, bool CanDelete)
{
    public bool CanCreate { get; init; }

    /// <summary>What the signatures say about a file's content; <c>null</c> for folders and in vaults that do
    /// not enforce signed contents.</summary>
    public VaultContentStatus? ContentStatus { get; init; }
}
