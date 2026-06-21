namespace TheVault.Api;

public sealed record VaultConnectionOptions(string VaultPath, string VaultPassword, string? KeyPath = null, string? KeyPassword = null, bool AllowUnencryptedKey = false);
