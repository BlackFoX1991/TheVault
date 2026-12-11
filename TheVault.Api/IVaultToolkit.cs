namespace TheVault.Api;

public interface IVaultToolkit
{
    IVaultClient CreateClient(VaultConnectionOptions connection);
    VaultInitializationResult InitializeVault(InitializeVaultRequest request);
    Task<VaultInitializationResult> InitializeVaultAsync(InitializeVaultRequest request, CancellationToken cancellationToken = default);
    KeyGenerationResult GenerateKey(KeyGenerationRequest request);
    Task<KeyGenerationResult> GenerateKeyAsync(KeyGenerationRequest request, CancellationToken cancellationToken = default);
    ProtectedKeyResult ProtectKey(ProtectKeyRequest request);
    Task<ProtectedKeyResult> ProtectKeyAsync(ProtectKeyRequest request, CancellationToken cancellationToken = default);
    PublicKeyExportResult ExportPublicKey(PublicKeyExportRequest request);
    Task<PublicKeyExportResult> ExportPublicKeyAsync(PublicKeyExportRequest request, CancellationToken cancellationToken = default);

    /// <summary>Rebuilds the freshness manifest from the current on-disk state (recovery after a
    /// crash). Requires the vault password. Re-blesses whatever is on disk, so it must not be used
    /// when tampering is suspected.</summary>
    IReadOnlyList<string> RepairVault(VaultConnectionOptions connection);
    Task<IReadOnlyList<string>> RepairVaultAsync(VaultConnectionOptions connection, CancellationToken cancellationToken = default);

    /// <summary>Like <see cref="RepairVaultAsync"/>, but returns a structured report. For a layout-2 vault
    /// (v0.9+) the repair never re-blesses: it verifies the committed state and removes leftovers of
    /// interrupted operations (<see cref="VaultVerificationOutcome.Cleaned"/>).</summary>
    Task<VaultVerificationReport> RepairVaultReportAsync(VaultConnectionOptions connection, CancellationToken cancellationToken = default);

    /// <summary>Sets (or clears, when <paramref name="newName"/> is null/empty) the friendly vault name
    /// stored in the MAC-protected <c>vault.json</c>. Requires the vault password (in the connection).</summary>
    IReadOnlyList<string> SetVaultName(VaultConnectionOptions connection, string? newName);
    Task<IReadOnlyList<string>> SetVaultNameAsync(VaultConnectionOptions connection, string? newName, CancellationToken cancellationToken = default);
    Task<VaultSessionPolicyStatus> GetSessionPolicyAsync(VaultConnectionOptions connection, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("This toolkit does not support vault session policies.");
    Task SetSessionPolicyAsync(VaultConnectionOptions connection, VaultSessionPolicy policy, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("This toolkit does not support vault session policies.");

    /// <summary>Rotates the vault password: re-encrypts the index, node segments and journal under a key
    /// derived from <paramref name="newVaultPassword"/> and re-stamps the metadata. The connection's
    /// <see cref="VaultConnectionOptions.VaultPassword"/> is the current (old) password.</summary>
    IReadOnlyList<string> ChangeVaultPassword(VaultConnectionOptions connection, string newVaultPassword);
    Task<IReadOnlyList<string>> ChangeVaultPasswordAsync(VaultConnectionOptions connection, string newVaultPassword, CancellationToken cancellationToken = default);

    /// <summary>Re-wraps the private key file at <paramref name="keyPath"/> with a new password.</summary>
    IReadOnlyList<string> ChangeKeyPassword(string keyPath, string oldKeyPassword, string newKeyPassword);
    Task<IReadOnlyList<string>> ChangeKeyPasswordAsync(string keyPath, string oldKeyPassword, string newKeyPassword, CancellationToken cancellationToken = default);

    /// <summary>Re-trusts the current vault state in the portable anti-rollback anchor (use only when an
    /// older snapshot was restored intentionally). Requires the vault password in the connection.</summary>
    IReadOnlyList<string> ResetRollbackAnchor(VaultConnectionOptions connection);
    Task<IReadOnlyList<string>> ResetRollbackAnchorAsync(VaultConnectionOptions connection, CancellationToken cancellationToken = default);
}
