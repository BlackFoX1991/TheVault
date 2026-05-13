namespace TheVault.Api;

public sealed record VaultInitializationResult(VaultOverview Overview, string KeyPath, string PublicKeyPath, IReadOnlyList<string> Messages);
