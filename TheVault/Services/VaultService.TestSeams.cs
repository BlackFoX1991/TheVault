namespace TheVault.Services;

public sealed partial class VaultService
{
    /// <summary>
    /// Test seam that plays an insider: someone who knows the vault password but has no vault key slot
    /// of their own. Loads metadata and index with the password alone, lets <paramref name="mutate"/>
    /// change them, and re-commits them with a valid MAC and freshness manifest. Nothing here is
    /// reachable from the CLI or API; tests use it to prove what the format catches on its own.
    /// </summary>
    internal static async Task MutateStateAsInsiderAsync(string vaultPath, string vaultPassword, Action<VaultMetadata, VaultIndex> mutate, bool commit = true)
    {
        vaultPath = FullPath(vaultPath);
        await using IAsyncDisposable access = await AcquireVaultWriteAsync(vaultPath, CancellationToken.None);
        VaultMetadata metadata = await LoadMetadataAsync(vaultPath, CancellationToken.None);
        byte[] vaultKey = CryptoService.DeriveKey(vaultPassword, metadata.Kdf);
        try
        {
            VerifyMetadataMac(metadata, vaultKey);
            VaultIndex index = await LoadIndexAsync(vaultPath, metadata, vaultKey, CancellationToken.None);
            mutate(metadata, index);
            if (!commit)
            {
                return;
            }

            await WriteStateAsync(vaultPath, metadata, index, vaultKey, CancellationToken.None);
            await SaveMetadataAsync(vaultPath, metadata, vaultKey, CancellationToken.None);
            CollectStateGarbage(vaultPath, metadata);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(vaultKey);
        }
    }
}
