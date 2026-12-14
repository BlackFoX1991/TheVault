namespace TheVault.Api;

public sealed class VaultToolkit : IVaultToolkit
{
    private readonly VaultService _service = new VaultService();

    public IVaultClient CreateClient(VaultConnectionOptions connection)
    {
        return new VaultClient(connection);
    }

    public VaultInitializationResult InitializeVault(InitializeVaultRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.VaultPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.VaultPassword);

        string keyPath = ResolveKeyPath(request.VaultPath, request.KeyPath);
        IReadOnlyList<string> messages = ConsoleCapture.Capture(() => _service.Init(BuildCliForInit(request)));
        VaultConnectionOptions connection = new VaultConnectionOptions(request.VaultPath, request.VaultPassword, request.KeyPath, request.KeyPassword);
        using VaultClient client = new VaultClient(connection);
        VaultOverview overview = client.GetOverview();
        return new VaultInitializationResult(overview, keyPath, CryptoService.GetPublicKeySidecarPath(keyPath), messages);
    }

    public async Task<VaultInitializationResult> InitializeVaultAsync(InitializeVaultRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.VaultPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.VaultPassword);

        string keyPath = ResolveKeyPath(request.VaultPath, request.KeyPath);
        IReadOnlyList<string> messages = await ConsoleCapture.CaptureAsync(() => _service.InitAsync(BuildCliForInit(request), cancellationToken));
        VaultConnectionOptions connection = new VaultConnectionOptions(request.VaultPath, request.VaultPassword, request.KeyPath, request.KeyPassword);
        using VaultClient client = new VaultClient(connection);
        VaultOverview overview = await client.GetOverviewAsync(cancellationToken);
        return new VaultInitializationResult(overview, keyPath, CryptoService.GetPublicKeySidecarPath(keyPath), messages);
    }

    public KeyGenerationResult GenerateKey(KeyGenerationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.KeyPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Password);

        IReadOnlyList<string> messages = ConsoleCapture.Capture(() => _service.KeyGen(BuildCliForKeyGen(request)));
        string keyPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(request.KeyPath));
        string publicKeyPath = CryptoService.GetPublicKeySidecarPath(keyPath);
        string keyId = CryptoService.Sha256Hex(File.ReadAllText(publicKeyPath, Encoding.UTF8));
        return new KeyGenerationResult(keyPath, publicKeyPath, keyId, messages);
    }

    public async Task<KeyGenerationResult> GenerateKeyAsync(KeyGenerationRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.KeyPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Password);

        IReadOnlyList<string> messages = await ConsoleCapture.CaptureAsync(() => _service.KeyGenAsync(BuildCliForKeyGen(request), cancellationToken));
        string keyPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(request.KeyPath));
        string publicKeyPath = CryptoService.GetPublicKeySidecarPath(keyPath);
        string keyId = CryptoService.Sha256Hex(await File.ReadAllTextAsync(publicKeyPath, Encoding.UTF8, cancellationToken));
        return new KeyGenerationResult(keyPath, publicKeyPath, keyId, messages);
    }

    public ProtectedKeyResult ProtectKey(ProtectKeyRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.SourcePrivateKeyPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.OutputKeyPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Password);

        IReadOnlyList<string> messages = ConsoleCapture.Capture(() => _service.ProtectKey(VaultCommandLineFactory.Create("protect-key", ("key", request.SourcePrivateKeyPath), ("out", request.OutputKeyPath), ("pass", request.Password))));
        string keyPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(request.OutputKeyPath));
        return new ProtectedKeyResult(keyPath, CryptoService.GetPublicKeySidecarPath(keyPath), messages);
    }

    public async Task<ProtectedKeyResult> ProtectKeyAsync(ProtectKeyRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.SourcePrivateKeyPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.OutputKeyPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Password);

        IReadOnlyList<string> messages = await ConsoleCapture.CaptureAsync(() => _service.ProtectKeyAsync(VaultCommandLineFactory.Create("protect-key", ("key", request.SourcePrivateKeyPath), ("out", request.OutputKeyPath), ("pass", request.Password)), cancellationToken));
        string keyPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(request.OutputKeyPath));
        return new ProtectedKeyResult(keyPath, CryptoService.GetPublicKeySidecarPath(keyPath), messages);
    }

    public PublicKeyExportResult ExportPublicKey(PublicKeyExportRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.KeyPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Password);

        IReadOnlyList<string> messages = ConsoleCapture.Capture(() => _service.ExportPublicKey(VaultCommandLineFactory.Create("public-key", ("key", request.KeyPath), ("pass", request.Password), ("out", request.OutputPath))));
        string keyPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(request.KeyPath));
        string outputPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(request.OutputPath ?? CryptoService.GetPublicKeySidecarPath(keyPath)));
        string publicPem = File.ReadAllText(outputPath, Encoding.UTF8);
        string keyId = CryptoService.Sha256Hex(publicPem);
        return new PublicKeyExportResult(outputPath, keyId, publicPem, messages);
    }

    public async Task<PublicKeyExportResult> ExportPublicKeyAsync(PublicKeyExportRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.KeyPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Password);

        IReadOnlyList<string> messages = await ConsoleCapture.CaptureAsync(() => _service.ExportPublicKeyAsync(VaultCommandLineFactory.Create("public-key", ("key", request.KeyPath), ("pass", request.Password), ("out", request.OutputPath)), cancellationToken));
        string keyPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(request.KeyPath));
        string outputPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(request.OutputPath ?? CryptoService.GetPublicKeySidecarPath(keyPath)));
        string publicPem = await File.ReadAllTextAsync(outputPath, Encoding.UTF8, cancellationToken);
        string keyId = CryptoService.Sha256Hex(publicPem);
        return new PublicKeyExportResult(outputPath, keyId, publicPem, messages);
    }

    public IReadOnlyList<string> RepairVault(VaultConnectionOptions connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        return ConsoleCapture.Capture(() => _service.Verify(VaultCommandLineFactory.ForConnection(connection, "verify", ("repair", "true"))));
    }

    public async Task<IReadOnlyList<string>> RepairVaultAsync(VaultConnectionOptions connection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        return await ConsoleCapture.CaptureAsync(() => _service.VerifyAsync(VaultCommandLineFactory.ForConnection(connection, "verify", ("repair", "true")), cancellationToken));
    }

    public async Task<VaultVerificationReport> RepairVaultReportAsync(VaultConnectionOptions connection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        (VaultVerificationReport report, IReadOnlyList<string> messages) = await ConsoleCapture.CaptureAsync(
            () => _service.VerifyReportAsync(VaultCommandLineFactory.ForConnection(connection, "verify", ("repair", "true")), cancellationToken));
        return report with { Messages = messages };
    }

    public Task<VaultSessionPolicyStatus> GetSessionPolicyAsync(VaultConnectionOptions connection, CancellationToken cancellationToken = default) =>
        _service.GetSessionPolicyAsync(VaultCommandLineFactory.ForConnection(connection, "session-policy"), cancellationToken);

    public Task SetSessionPolicyAsync(VaultConnectionOptions connection, VaultSessionPolicy policy, CancellationToken cancellationToken = default) =>
        _service.SetSessionPolicyAsync(VaultCommandLineFactory.ForConnection(connection, "session-policy"), policy, cancellationToken);

    public IReadOnlyList<string> SetVaultName(VaultConnectionOptions connection, string? newName)
    {
        ArgumentNullException.ThrowIfNull(connection);
        return ConsoleCapture.Capture(() => _service.SetVaultName(VaultCommandLineFactory.ForConnection(connection, "set-name", ("name", newName))));
    }

    public async Task<IReadOnlyList<string>> SetVaultNameAsync(VaultConnectionOptions connection, string? newName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        return await ConsoleCapture.CaptureAsync(() => _service.SetVaultNameAsync(VaultCommandLineFactory.ForConnection(connection, "set-name", ("name", newName)), cancellationToken));
    }

    public IReadOnlyList<string> ChangeVaultPassword(VaultConnectionOptions connection, string newVaultPassword)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrWhiteSpace(newVaultPassword);
        return ConsoleCapture.Capture(() => _service.ChangeVaultPassword(VaultCommandLineFactory.ForConnection(connection, "change-password", ("new-pass", newVaultPassword))));
    }

    public async Task<IReadOnlyList<string>> ChangeVaultPasswordAsync(VaultConnectionOptions connection, string newVaultPassword, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrWhiteSpace(newVaultPassword);
        return await ConsoleCapture.CaptureAsync(() => _service.ChangeVaultPasswordAsync(VaultCommandLineFactory.ForConnection(connection, "change-password", ("new-pass", newVaultPassword)), cancellationToken));
    }

    public IReadOnlyList<string> ChangeKeyPassword(string keyPath, string oldKeyPassword, string newKeyPassword)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(newKeyPassword);
        return ConsoleCapture.Capture(() => _service.ChangeKeyPassword(VaultCommandLineFactory.Create("change-key-password", ("key", keyPath), ("pass", oldKeyPassword), ("new-pass", newKeyPassword))));
    }

    public async Task<IReadOnlyList<string>> ChangeKeyPasswordAsync(string keyPath, string oldKeyPassword, string newKeyPassword, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(keyPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(newKeyPassword);
        return await ConsoleCapture.CaptureAsync(() => _service.ChangeKeyPasswordAsync(VaultCommandLineFactory.Create("change-key-password", ("key", keyPath), ("pass", oldKeyPassword), ("new-pass", newKeyPassword)), cancellationToken));
    }

    public IReadOnlyList<string> ResetRollbackAnchor(VaultConnectionOptions connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        return ConsoleCapture.Capture(() => _service.ResetAnchor(VaultCommandLineFactory.ForConnection(connection, "reset-anchor")));
    }

    public async Task<IReadOnlyList<string>> ResetRollbackAnchorAsync(VaultConnectionOptions connection, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        return await ConsoleCapture.CaptureAsync(() => _service.ResetAnchorAsync(VaultCommandLineFactory.ForConnection(connection, "reset-anchor"), cancellationToken));
    }

    private static CommandLine BuildCliForInit(InitializeVaultRequest request)
    {
        return VaultCommandLineFactory.Create(
            "init",
            ("path", request.VaultPath),
            ("pass", request.VaultPassword),
            ("key", request.KeyPath),
            ("key-pass", request.KeyPassword),
            ("force", request.Force ? "true" : null),
            ("compress", request.Compress ? "true" : null),
            ("name", request.Name),
            ("argon-memory", request.ArgonMemoryKiB?.ToString()),
            ("argon-iterations", request.ArgonIterations?.ToString()),
            ("argon-parallelism", request.ArgonParallelism?.ToString()),
            ("profile", request.Profile is { } profile ? ProfileOption(profile) : null));
    }

    public Task<VaultBackupResult> BackupAsync(string vaultPath, string target, IProgress<VaultOperationProgress>? progress = null,
        CancellationToken cancellationToken = default, VaultStateStamp? knownState = null, bool fullCheck = false) =>
        VaultBackupService.BackupAsync(vaultPath, target, progress, cancellationToken, knownState, fullCheck);

    public Task<IReadOnlyList<VaultBackupSet>> ListBackupsAsync(string target, string? vaultId = null, CancellationToken cancellationToken = default) =>
        VaultBackupService.ListAsync(target, vaultId, cancellationToken);

    public async Task<VaultBackupVerification> VerifyBackupAsync(string target, string? vaultId = null, string? setId = null,
        VaultConnectionOptions? deepCheck = null, IProgress<VaultOperationProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        if (deepCheck is null)
            return await VaultBackupService.VerifyAsync(target, vaultId, setId, progress, cancellationToken);
        CommandLine cli = VaultCommandLineFactory.ForConnection(deepCheck, "backup-verify", ("from", target), ("vault-id", vaultId), ("set", setId), ("deep", "true"));
        return (await ConsoleCapture.CaptureAsync(() => _service.VerifyBackupAsync(cli, progress, cancellationToken))).Result;
    }

    public async Task<VaultBackupRestoreResult> RestoreBackupAsync(string target, VaultConnectionOptions restoreTo, string? vaultId = null,
        string? setId = null, IProgress<VaultOperationProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        CommandLine cli = VaultCommandLineFactory.ForConnection(restoreTo, "backup-restore", ("from", target), ("to", restoreTo.VaultPath),
            ("vault-id", vaultId), ("set", setId));
        return (await ConsoleCapture.CaptureAsync(() => _service.RestoreBackupAsync(cli, progress, cancellationToken))).Result;
    }

    private static CommandLine BuildCliForKeyGen(KeyGenerationRequest request) =>
        VaultCommandLineFactory.Create("keygen", ("key", request.KeyPath), ("pass", request.Password),
            ("profile", ProfileOption(request.Profile)),
            ("bits", request.Profile == VaultCryptoProfile.Rsa ? request.Bits.ToString() : null));

    private static string ProfileOption(VaultCryptoProfile profile) => profile switch
    {
        VaultCryptoProfile.Rsa => "rsa",
        VaultCryptoProfile.PostQuantum => "post-quantum",
        _ => throw new ArgumentOutOfRangeException(nameof(profile))
    };

    private static string ResolveKeyPath(string vaultPath, string? keyPath)
    {
        string expandedVaultPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(vaultPath));
        string resolvedKeyPath = keyPath ?? Path.Combine(expandedVaultPath, "keys", "owner.key.json");
        return Path.GetFullPath(Environment.ExpandEnvironmentVariables(resolvedKeyPath));
    }
}
