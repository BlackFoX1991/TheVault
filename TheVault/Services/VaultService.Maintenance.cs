namespace TheVault.Services;

public sealed partial class VaultService
{
    // --- Vault maintenance: rename, credential rotation -------------------------------------
    // These operations edit a vault's own metadata/keys outside the normal node-mutation flow.
    // They take their own write lock and verify the metadata MAC before changing anything.

    public void SetVaultName(CommandLine cli)
    {
        SetVaultNameAsync(cli).GetAwaiter().GetResult();
    }

    /// <summary>Sets (or clears) the friendly vault name in <c>vault.json</c> and re-stamps the
    /// MAC-protected metadata. Requires the vault password.</summary>
    public async Task SetVaultNameAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        string vaultPath = FullPath(cli.Need("path"));
        string vaultPassword = cli.Need("pass");
        string? newName = NormalizeOptionalName(cli.Get("name"));

        await using IAsyncDisposable access = await VaultAccessCoordinator.AcquireWriteAsync(vaultPath, cancellationToken);
        VaultMetadata metadata = await LoadMetadataAsync(vaultPath, cancellationToken);
        byte[] vaultKey = CryptoService.DeriveKey(vaultPassword, metadata.Kdf);
        try
        {
            VerifyMetadataMac(metadata, vaultKey);
            metadata.Name = newName;
            await SaveMetadataAsync(vaultPath, metadata, vaultKey, cancellationToken);
            VaultOutput.Write(newName is null ? "Vault name cleared." : "Vault name set: " + newName);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(vaultKey);
        }
    }

    public void ResetAnchor(CommandLine cli)
    {
        ResetAnchorAsync(cli).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Re-trusts the current vault state in the portable anti-rollback anchor next to the key: overwrites
    /// the recorded generation with the current one, so a deliberately restored older snapshot stops being
    /// reported as a rollback. Requires the vault password (the metadata MAC is verified first); the
    /// rollback check itself is intentionally skipped.
    /// </summary>
    public async Task ResetAnchorAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        string vaultPath = FullPath(cli.Need("path"));
        string vaultPassword = cli.Need("pass");
        string keyPath = FullPath(GetKeyPath(cli, vaultPath));

        await using IAsyncDisposable access = await VaultAccessCoordinator.AcquireWriteAsync(vaultPath, cancellationToken);
        VaultMetadata metadata = await LoadMetadataAsync(vaultPath, cancellationToken);
        byte[] vaultKey = CryptoService.DeriveKey(vaultPassword, metadata.Kdf);
        try
        {
            VerifyMetadataMac(metadata, vaultKey);
            VaultAnchorStore.Record(keyPath, vaultKey, metadata);
            VaultOutput.Write("Anti-rollback anchor reset to the current vault state.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(vaultKey);
        }
    }

    public void ChangeKeyPassword(CommandLine cli)
    {
        ChangeKeyPasswordAsync(cli).GetAwaiter().GetResult();
    }

    /// <summary>Re-wraps the private RSA key file with a new password (loads it with the old password,
    /// saves it encrypted under the new one). Independent of any vault.</summary>
    public async Task ChangeKeyPasswordAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        string keyPath = FullPath(cli.Need("key"));
        string oldPassword = cli.Need("pass");
        string newPassword = cli.Need("new-pass");
        if (string.IsNullOrWhiteSpace(newPassword))
        {
            throw new ArgumentException("The new key password must not be empty.");
        }

        using RSA rsa = await CryptoService.LoadPrivateKeyAsync(keyPath, oldPassword, cli.Flag("allow-unencrypted-key"), cancellationToken);
        await CryptoService.SaveEncryptedPrivateKeyAsync(keyPath, rsa, newPassword, cancellationToken);
        VaultOutput.Write("Key password changed: " + keyPath);
    }

    public void ChangeVaultPassword(CommandLine cli)
    {
        ChangeVaultPasswordAsync(cli).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Rotates the vault password. The vault key is derived directly from the password, so this
    /// re-encrypts everything that lives under it - the encrypted index, every node segment and the
    /// journal records - using a fresh KDF salt, then rebuilds the freshness manifest and re-stamps
    /// the metadata MAC under the new key. File payloads (objects) are wrapped with per-file keys, not
    /// the vault key, so they are left untouched. The private key and its password are unaffected.
    /// <para>WARNING: this rewrites multiple files; an interrupt mid-rotation can leave the vault in a
    /// mixed-key state that opens under neither password. It holds the write lock for the duration.</para>
    /// </summary>
    public async Task ChangeVaultPasswordAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        string vaultPath = FullPath(cli.Need("path"));
        string oldPassword = cli.Need("pass");
        string newPassword = cli.Need("new-pass");
        if (string.IsNullOrWhiteSpace(newPassword))
        {
            throw new ArgumentException("The new vault password must not be empty.");
        }

        await using IAsyncDisposable access = await VaultAccessCoordinator.AcquireWriteAsync(vaultPath, cancellationToken);
        VaultMetadata metadata = await LoadMetadataAsync(vaultPath, cancellationToken);
        string vaultId = metadata.VaultId;

        byte[] oldKey = CryptoService.DeriveKey(oldPassword, metadata.Kdf);
        byte[]? newKey = null;
        try
        {
            VerifyMetadataMac(metadata, oldKey);
            // Only after decryption do the confidential fields (incl. the manifest) become readable.
            bool manifest = IsStateManifestEnabled(metadata);

            KdfInfo newKdf = CryptoService.NewKdf();
            newKey = CryptoService.DeriveKey(newPassword, newKdf);

            // Snapshot the files this rewrite touches so an interrupt rolls back to the old password.
            VaultRotationRecovery.Backup(vaultPath);
            try
            {
            Dictionary<string, string> digests = new(StringComparer.Ordinal);

            // 1) Encrypted index.
            string indexPath = Path.Combine(vaultPath, metadata.IndexFile);
            byte[] indexAad = Encoding.UTF8.GetBytes("TheVault.Index:" + vaultId);
            EncryptedPacket indexPacket = await ReadJsonFileAsync<EncryptedPacket>(indexPath, cancellationToken)
                ?? throw new InvalidDataException("Invalid encrypted index packet.");
            EncryptedPacket newIndexPacket = ReEncrypt(oldKey, newKey, indexPacket, indexAad);
            await WriteJsonFileAsync(indexPath, newIndexPacket, cancellationToken);
            digests["index"] = CryptoService.PacketDigest(newIndexPacket);

            // 2) Node segments.
            byte[] oldSegKey = CryptoService.DeriveSubKey(oldKey, "TheVault.SegmentKey:v1:" + vaultId);
            byte[] newSegKey = CryptoService.DeriveSubKey(newKey, "TheVault.SegmentKey:v1:" + vaultId);
            try
            {
                string segmentsDirectory = Path.Combine(vaultPath, "segments");
                if (Directory.Exists(segmentsDirectory))
                {
                    foreach (string file in Directory.EnumerateFiles(segmentsDirectory, "*.seg"))
                    {
                        string hash = Path.GetFileNameWithoutExtension(file);
                        byte[] segAad = Encoding.UTF8.GetBytes("TheVault.Segment:" + vaultId + ":" + hash);
                        EncryptedPacket segPacket = JsonSerializer.Deserialize<EncryptedPacket>(
                            await File.ReadAllTextAsync(file, Encoding.UTF8, cancellationToken), JsonOptions.Compact)
                            ?? throw new InvalidDataException("Invalid node segment packet: " + file);
                        EncryptedPacket newSegPacket = ReEncrypt(oldSegKey, newSegKey, segPacket, segAad);
                        await AtomicFile.WriteAllTextAsync(file, JsonSerializer.Serialize(newSegPacket, JsonOptions.Compact), Encoding.UTF8, cancellationToken);
                        digests[hash] = CryptoService.PacketDigest(newSegPacket);
                    }
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(oldSegKey);
                CryptographicOperations.ZeroMemory(newSegKey);
            }

            // 3) Journal records (signatures and hash-chain preserved).
            byte[] oldJournalKey = CryptoService.DeriveSubKey(oldKey, VaultJournalStore.GetJournalKeyInfo(vaultId));
            byte[] newJournalKey = CryptoService.DeriveSubKey(newKey, VaultJournalStore.GetJournalKeyInfo(vaultId));
            try
            {
                await VaultJournalStore.RewriteAsync(vaultPath, oldJournalKey, newJournalKey, vaultId, cancellationToken);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(oldJournalKey);
                CryptographicOperations.ZeroMemory(newJournalKey);
            }

            // 4) Metadata: new KDF, refreshed manifest, MAC re-stamped under the new key.
            metadata.Kdf = newKdf;
            if (manifest)
            {
                metadata.StateDigests = digests;
                metadata.Generation++;
            }

            await SaveMetadataAsync(vaultPath, metadata, newKey, cancellationToken);
            VaultRotationRecovery.Commit(vaultPath);
            // Re-stamp the anchor under the new key (its MAC is keyed by the vault key, which just changed).
            VaultAnchorStore.Record(FullPath(GetKeyPath(cli, vaultPath)), newKey, metadata);
            VaultOutput.Write("Vault password changed. Re-encrypted index, segments and journal under the new key.");
            }
            catch
            {
                // Roll the half-rewritten files back so the vault still opens with the old password.
                VaultRotationRecovery.Restore(vaultPath);
                throw;
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(oldKey);
            if (newKey is not null)
            {
                CryptographicOperations.ZeroMemory(newKey);
            }
        }
    }

    private static EncryptedPacket ReEncrypt(byte[] oldKey, byte[] newKey, EncryptedPacket packet, byte[] aad)
    {
        byte[] plaintext = CryptoService.DecryptAesGcm(oldKey, packet, aad);
        try
        {
            return CryptoService.EncryptAesGcm(newKey, plaintext, aad);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }
}
