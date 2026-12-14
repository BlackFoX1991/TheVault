namespace TheVault.Models;

/// <summary>Result of re-encrypting the file objects of a vault in the current format.</summary>
/// <param name="Upgraded">Objects re-encrypted (current files, earlier versions and trash items).</param>
/// <param name="Skipped">Old-format objects left as they are (unbound objects in the trash, or no owner slot).</param>
public sealed record VaultObjectUpgradeResult(int Upgraded, int Skipped);
