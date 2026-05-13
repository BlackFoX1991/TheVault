namespace TheVault.Models;

public sealed record VaultSessionInfo(string VaultPath, string ActorId, string ActorName, string OwnerId, string KeyPath);
