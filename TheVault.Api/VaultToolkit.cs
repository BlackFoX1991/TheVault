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
        VaultOverview overview = new VaultClient(connection).GetOverview();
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
        VaultOverview overview = await new VaultClient(connection).GetOverviewAsync(cancellationToken);
        return new VaultInitializationResult(overview, keyPath, CryptoService.GetPublicKeySidecarPath(keyPath), messages);
    }

    public KeyGenerationResult GenerateKey(KeyGenerationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.KeyPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Password);

        IReadOnlyList<string> messages = ConsoleCapture.Capture(() => _service.KeyGen(VaultCommandLineFactory.Create("keygen", ("key", request.KeyPath), ("pass", request.Password), ("bits", request.Bits.ToString()))));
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

        IReadOnlyList<string> messages = await ConsoleCapture.CaptureAsync(() => _service.KeyGenAsync(VaultCommandLineFactory.Create("keygen", ("key", request.KeyPath), ("pass", request.Password), ("bits", request.Bits.ToString())), cancellationToken));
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

    private static CommandLine BuildCliForInit(InitializeVaultRequest request)
    {
        return VaultCommandLineFactory.Create(
            "init",
            ("path", request.VaultPath),
            ("pass", request.VaultPassword),
            ("key", request.KeyPath),
            ("key-pass", request.KeyPassword),
            ("force", request.Force ? "true" : null));
    }

    private static string ResolveKeyPath(string vaultPath, string? keyPath)
    {
        string expandedVaultPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(vaultPath));
        string resolvedKeyPath = keyPath ?? Path.Combine(expandedVaultPath, "keys", "owner.key.json");
        return Path.GetFullPath(Environment.ExpandEnvironmentVariables(resolvedKeyPath));
    }
}
