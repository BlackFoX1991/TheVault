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

    /// <summary>Backs up the vault at <paramref name="vaultPath"/> into <paramref name="target"/>
    /// (<c>&lt;target&gt;\TheVault-Backup\&lt;vault id&gt;</c>). Incremental and without password: the
    /// encrypted files are copied as they are. Older backups are thinned out (7 days, 4 weeks, 12 months).
    /// The generation of <paramref name="knownState"/> (<see cref="VaultOverview.StateStamp"/> of an open session)
    /// is recorded for display while the vault is still in that state. Files the vault never rewrites that the
    /// previous backup saw unchanged are not read again; <paramref name="fullCheck"/> reads and hashes every file
    /// and every stored copy (and replaces a damaged copy).</summary>
    Task<VaultBackupResult> BackupAsync(string vaultPath, string target, IProgress<VaultOperationProgress>? progress = null,
        CancellationToken cancellationToken = default, VaultStateStamp? knownState = null, bool fullCheck = false);

    /// <summary>The backups under <paramref name="target"/>, oldest first. <paramref name="vaultId"/> may be
    /// omitted when the folder holds backups of one vault only.</summary>
    Task<IReadOnlyList<VaultBackupSet>> ListBackupsAsync(string target, string? vaultId = null, CancellationToken cancellationToken = default);

    /// <summary>Checks a backup (the newest unless <paramref name="setId"/> names one): every file present
    /// and unchanged. With <paramref name="deepCheck"/> credentials it is also restored into a temporary
    /// folder and verified there (<see cref="VaultConnectionOptions.VaultPath"/> is not used).</summary>
    Task<VaultBackupVerification> VerifyBackupAsync(string target, string? vaultId = null, string? setId = null,
        VaultConnectionOptions? deepCheck = null, IProgress<VaultOperationProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>Restores a backup into <see cref="VaultConnectionOptions.VaultPath"/> of
    /// <paramref name="restoreTo"/>, a new or empty folder, and opens it with those credentials: the
    /// caller's anti-rollback anchor re-trusts it, a signed restore-backup entry is recorded and the
    /// vault is verified.</summary>
    Task<VaultBackupRestoreResult> RestoreBackupAsync(string target, VaultConnectionOptions restoreTo, string? vaultId = null,
        string? setId = null, IProgress<VaultOperationProgress>? progress = null, CancellationToken cancellationToken = default);
}
