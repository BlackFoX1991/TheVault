namespace TheVault.Models;

public sealed record VaultDirectoryView(string Path, List<VaultEntryView> Entries, bool CanCreate, bool CanGrant, bool CanDelete);
