namespace TheVault.Models;

public sealed record VaultPermissionView(string UserId, string UserName, List<string> Rights, string Source)
{
    /// <summary>Who signed the grant (direct grants in vaults with signed rights).</summary>
    public string? GrantedBy { get; init; }

    public string? GrantedByName { get; init; }

    /// <summary>A creator grant: the user gave it to themselves for what they created (worth the delete right).</summary>
    public bool CreatorGrant { get; init; }

    /// <summary>False when the vault enforces signed rights and no valid signature backs the grant: it is ignored.</summary>
    public bool IsValid { get; init; } = true;
}
