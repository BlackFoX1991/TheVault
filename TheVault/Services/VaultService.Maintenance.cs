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
            if (!await VaultAnchorStore.TryRecordAsync(keyPath, vaultKey, metadata, allowRegression: true))
            {
                throw new IOException("The anti-rollback anchor next to the key could not be written: " + keyPath);
            }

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
    /// A vault in an older layout moves to the current one in the same step.</para>
    /// <para>The vault is opened like for any other change: the anti-rollback anchor is checked (a rotation
    /// must not bless a rolled-back copy) and the rotation is recorded as a signed journal entry, so it
    /// needs the caller's key.</para>
    /// </summary>
    public async Task ChangeVaultPasswordAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        string vaultPath = FullPath(cli.Need("path"));
        string newPassword = cli.Need("new-pass");
        if (string.IsNullOrWhiteSpace(newPassword))
        {
            throw new ArgumentException("The new vault password must not be empty.");
        }

        await using IAsyncDisposable access = await AcquireVaultWriteAsync(vaultPath, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        VaultMetadata metadata = ctx.Metadata;
        VaultIndex index = ctx.Index;
        string vaultId = metadata.VaultId;
        HashSet<string> previousFiles = CommittedStateFiles(vaultPath, metadata);

        byte[]? newKey = null;
        byte[]? newSegmentKey = null;
        byte[]? newNameKey = null;
        byte[]? newRecordKey = null;
        try
        {
            // Load and check the complete journal under the old key before anything is written.
            List<JournalEntry> journal;
            byte[] oldJournalKey = CryptoService.DeriveSubKey(ctx.VaultKey, VaultJournalStore.GetJournalKeyInfo(vaultId));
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

            // The rotation itself is signed into the journal like every other change.
            AddJournal(ctx, ChangePasswordAction, "/", new { type = ChangePasswordAction });
            PreparedJournal? prepared = await PrepareJournalAsync(ctx, cancellationToken);
            journal.AddRange(ctx.PendingJournal);
            ctx.PendingJournal.Clear();
            if (prepared is { Chained: true })
            {
                metadata.JournalCount = prepared.Count;
                metadata.JournalHeadHash = prepared.HeadHash;
            }

            KdfInfo newKdf = CryptoService.NewKdf();
            newKey = CryptoService.DeriveKey(newPassword, newKdf);
            newSegmentKey = DeriveSegmentKey(newKey, vaultId);
            newNameKey = DeriveSegmentNameKey(newKey, vaultId);
            index.Nodes = index.Nodes.CreateRekeyedCopy(newSegmentKey, newNameKey);
            newRecordKey = DeriveRecordKey(newKey, vaultId);
            index.History = index.History.CreateRekeyedCopy(newRecordKey);
            index.TrashItems = index.TrashItems.CreateRekeyedCopy(newRecordKey);
            index.PersistedHash = null;
            SetCurrentLayout(metadata);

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
            metadata.LastCommitUtc = UtcNow.ToString("O");
            await SaveMetadataAsync(vaultPath, metadata, newKey, CancellationToken.None);
            CommitStep("metadata");
            _credentials?.EvictVaultKey();
            CollectCommittedStateGarbage(vaultPath, metadata, previousFiles);
            CommitStep("gc");
            // The anchor MAC is keyed by the vault's anchor secret, which the rotation keeps; recording moves
            // the anchor to the rotation's generation (and upgrades an entry still keyed by the old key).
            await VaultAnchorStore.RecordAsync(ctx.KeyPath, newKey, metadata);
            VaultOutput.Write("Vault password changed. Re-encrypted index, segments and journal under the new key.");
        }
        finally
        {
            foreach (byte[]? key in new[] { newKey, newSegmentKey, newNameKey, newRecordKey })
            {
                if (key is not null)
                {
                    CryptographicOperations.ZeroMemory(key);
                }
            }
        }
    }

    private const string ChangePasswordAction = "change-password";
}
