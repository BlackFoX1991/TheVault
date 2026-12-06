namespace TheVault.Models;

public sealed record VaultSessionPolicy(int IdleMinutes, int MaximumMinutes)
{
    public const int LimitMinutes = 1440;
    public static VaultSessionPolicy Default { get; } = new(5, 15);

    public bool IsValid => IdleMinutes >= 1 && MaximumMinutes >= IdleMinutes && MaximumMinutes <= LimitMinutes;
}

public sealed record VaultSessionPolicyStatus(VaultSessionPolicy Policy, bool CanChange);
