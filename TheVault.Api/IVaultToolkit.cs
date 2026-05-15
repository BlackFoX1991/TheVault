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
}
