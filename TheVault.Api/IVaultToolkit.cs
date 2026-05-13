namespace TheVault.Api;

public interface IVaultToolkit
{
    IVaultClient CreateClient(VaultConnectionOptions connection);
    VaultInitializationResult InitializeVault(InitializeVaultRequest request);
    KeyGenerationResult GenerateKey(KeyGenerationRequest request);
    ProtectedKeyResult ProtectKey(ProtectKeyRequest request);
    PublicKeyExportResult ExportPublicKey(PublicKeyExportRequest request);
}
