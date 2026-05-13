namespace TheVault.Models;

public sealed record VaultPermissionView(string UserId, string UserName, List<string> Rights, string Source);
