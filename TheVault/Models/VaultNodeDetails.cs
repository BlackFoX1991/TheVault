namespace TheVault.Models;

public sealed record VaultNodeDetails(string Path, string Name, string Type, string ParentPath, long Size, string CreatedUtc, string ModifiedUtc, List<VaultPermissionView> DirectPermissions, List<VaultPermissionView> InheritedPermissions, bool CanRead, bool CanWrite, bool CanList, bool CanGrant, bool CanDelete);
