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

        await using IAsyncDisposable access = await AcquireVaultWriteAsync(vaultPath, cancellationToken);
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

        await using IAsyncDisposable access = await AcquireVaultWriteAsync(vaultPath, cancellationToken);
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

    /// <summary>Re-wraps the private key file with a new password (loads it with the old password,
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

        using VaultIdentity identity = await VaultIdentity.LoadAsync(keyPath, oldPassword, cli.Flag("allow-unencrypted-key"), cancellationToken);
        await identity.SaveAsync(keyPath, newPassword, cancellationToken);
        VaultOutput.Write("Key password changed: " + keyPath);
    }

    public void ChangeVaultPassword(CommandLine cli)
    {
        ChangeVaultPasswordAsync(cli).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Rotates the vault password. The vault key is derived directly from the password, so everything that
    /// lives under it - the encrypted index, every node segment and the journal records - is re-encrypted
    /// under a key from a fresh KDF salt, and the metadata MAC is re-stamped. File payloads (objects) are
    /// wrapped with per-file keys, not the vault key, so they are left untouched. The private key and its
    /// password are unaffected.
    /// <para>Atomic (shadow paging): the re-encrypted index, segments and journal are written as NEW files;
    /// the old ones stay valid until the metadata with the new KDF - the single commit point - replaces
    /// vault.json. A crash before that leaves the old password working, a crash after it the new one.
    /// A layout-1 vault moves to layout 2 in the same step.</para>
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

        await using IAsyncDisposable access = await AcquireVaultWriteAsync(vaultPath, cancellationToken);
        VaultMetadata metadata = await LoadMetadataAsync(vaultPath, cancellationToken);
        string vaultId = metadata.VaultId;

        byte[] oldKey = CryptoService.DeriveKey(oldPassword, metadata.Kdf);
        byte[]? newKey = null;
        byte[]? newSegmentKey = null;
        try
        {
            VerifyMetadataMac(metadata, oldKey);

            // Load and check the complete state under the old key before anything is written.
            VaultIndex index = await LoadIndexAsync(vaultPath, metadata, oldKey, cancellationToken);
            List<JournalEntry> journal;
            byte[] oldJournalKey = CryptoService.DeriveSubKey(oldKey, VaultJournalStore.GetJournalKeyInfo(vaultId));
            try
            {
                journal = await VaultJournalStore.ReadAllAsync(vaultPath, GetJournalLocation(metadata), oldJournalKey, vaultId, strict: true, cancellationToken);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(oldJournalKey);
            }

            if (IsChainedJournal(metadata))
            {
                // Adopts complete records a layout-1 crash left past the anchor, as the next write would.
                (long count, string head) = ValidateJournalChain(journal, metadata);
                metadata.JournalCount = count;
                metadata.JournalHeadHash = head;
            }

            KdfInfo newKdf = CryptoService.NewKdf();
            newKey = CryptoService.DeriveKey(newPassword, newKdf);
            newSegmentKey = DeriveSegmentKey(newKey, vaultId);
            index.Nodes = index.Nodes.CreateRekeyedCopy(newSegmentKey);
            byte[] newRecordKey = DeriveRecordKey(newKey, vaultId);
            index.History = index.History.CreateRekeyedCopy(newRecordKey);
            index.TrashItems = index.TrashItems.CreateRekeyedCopy(newRecordKey);
            index.PersistedHash = null;
            if (!metadata.IsShadowLayout)
            {
                SetShadowLayout(metadata);
            }

            // 1) + 2) Index and every segment under the new key, as new files.
            await WriteStateAsync(vaultPath, metadata, index, newKey, cancellationToken);

            // 3) The journal records (signatures and hash chain preserved) into a new journal file.
            byte[] newJournalKey = CryptoService.DeriveSubKey(newKey, VaultJournalStore.GetJournalKeyInfo(vaultId));
            try
            {
                (metadata.JournalFile, long journalLength) = await VaultJournalStore.WriteNewFileAsync(vaultPath, newJournalKey, vaultId, journal, cancellationToken);
                metadata.JournalLength = journalLength;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(newJournalKey);
            }

            CommitStep("journal");

            // 4) Commit: metadata with the new KDF, manifest and journal file, MAC'd under the new key.
            metadata.Kdf = newKdf;
            await SaveMetadataAsync(vaultPath, metadata, newKey, CancellationToken.None);
            CommitStep("metadata");
            CollectCommittedStateGarbage(vaultPath, metadata);
            CommitStep("gc");
            // Re-stamp the anchor under the new key (its MAC is keyed by the vault key, which just changed).
            VaultAnchorStore.Record(FullPath(GetKeyPath(cli, vaultPath)), newKey, metadata);
            VaultOutput.Write("Vault password changed. Re-encrypted index, segments and journal under the new key.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(oldKey);
            if (newKey is not null)
            {
                CryptographicOperations.ZeroMemory(newKey);
            }

            if (newSegmentKey is not null)
            {
                CryptographicOperations.ZeroMemory(newSegmentKey);
            }
        }
    }
}
