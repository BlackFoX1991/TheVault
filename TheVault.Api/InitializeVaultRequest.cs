namespace TheVault.Api;

public sealed record InitializeVaultRequest(string VaultPath, string VaultPassword, string? KeyPath = null, string? KeyPassword = null, bool Force = false);
