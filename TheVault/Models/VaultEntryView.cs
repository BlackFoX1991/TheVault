namespace TheVault.Models;

public sealed record VaultEntryView(string Path, string Name, string Type, long Size, string ModifiedUtc, bool CanRead, bool CanWrite, bool CanList, bool CanGrant, bool CanDelete)
{
    public bool CanCreate { get; init; }
}
