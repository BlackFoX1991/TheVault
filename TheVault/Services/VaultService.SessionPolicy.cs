namespace TheVault.Services;

public sealed partial class VaultService
{
    private const string SessionPolicyAction = "session-timeout-policy";

    public async Task<VaultSessionPolicyStatus> GetSessionPolicyAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        VaultSessionPolicy policy = await ReadSessionPolicyAsync(ctx, cancellationToken);
        return new VaultSessionPolicyStatus(policy, IsChainedJournal(ctx.Metadata) && ctx.ActorId == ctx.Metadata.OwnerId);
    }

    public async Task SetSessionPolicyAsync(CommandLine cli, VaultSessionPolicy policy, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (!policy.IsValid)
            throw new ArgumentOutOfRangeException(nameof(policy));

        await using IAsyncDisposable access = await AcquireWriteAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        if (ctx.ActorId != ctx.Metadata.OwnerId)
            throw new UnauthorizedAccessException("Only the vault owner can change the session policy.");
        if (!IsChainedJournal(ctx.Metadata))
            throw new InvalidOperationException("Changing the session policy requires a chained vault journal.");
        if (await ReadSessionPolicyAsync(ctx, cancellationToken) == policy)
            return;

        AddJournal(ctx, SessionPolicyAction, "/", new { type = SessionPolicyAction, policy.IdleMinutes, policy.MaximumMinutes });
        cancellationToken.ThrowIfCancellationRequested();
        await SaveIndexAsync(ctx, CancellationToken.None);
    }

    private static async Task<VaultSessionPolicy> ReadSessionPolicyAsync(VaultContext ctx, CancellationToken cancellationToken)
    {
        if (!IsChainedJournal(ctx.Metadata))
            return VaultSessionPolicy.Default;

        JournalEntry? entry = await FindSessionPolicyEntryAsync(ctx, cancellationToken);
        if (entry is null)
            return VaultSessionPolicy.Default;

        using VaultIdentity owner = VaultIdentity.ImportPublicKey(ctx.Metadata.OwnerPublicPem);
        if (entry.ActorId != ctx.Metadata.OwnerId || !owner.Verify(BuildJournalSigningPayload(ctx.Metadata.VaultId, entry), entry.SignatureBase64))
            throw new InvalidDataException("Invalid signature on the vault session policy.");

        VaultSessionPolicy? policy = JsonSerializer.Deserialize<VaultSessionPolicy>(entry.OperationJson, JsonOptions.Compact);
        return policy is { IsValid: true } ? policy : throw new InvalidDataException("Invalid vault session policy.");
    }

    /// <summary>What a scan of a vault's committed journal found: the latest session policy entry up to a
    /// chain head (count, hash) at a committed length of one journal file.</summary>
    private sealed record SessionPolicyScan(string JournalFile, long Count, string HeadHash, long Length, JournalEntry? Entry);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, SessionPolicyScan> SessionPolicyScans = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The latest committed session policy entry. The first call reads and checks the whole journal; later
    /// calls in this process read only the records committed since, and accept them only when they extend the
    /// chain from the head seen before to the head the metadata anchors. The chain hashes pin every earlier
    /// record, so the earlier result still holds.
    /// </summary>
    private static async Task<JournalEntry?> FindSessionPolicyEntryAsync(VaultContext ctx, CancellationToken cancellationToken)
    {
        VaultMetadata metadata = ctx.Metadata;
        string vaultId = metadata.VaultId;
        long committed = metadata.JournalCount!.Value;
        string head = metadata.JournalHeadHash ?? JournalGenesisHash(vaultId);
        string file = metadata.JournalFile ?? VaultJournalStore.DefaultJournalFile;
        string cacheKey = vaultId + "|" + ctx.VaultPath;
        byte[] journalKey = CryptoService.DeriveSubKey(ctx.VaultKey, VaultJournalStore.GetJournalKeyInfo(vaultId));
        try
        {
            if (metadata.JournalLength is long length && SessionPolicyScans.TryGetValue(cacheKey, out SessionPolicyScan? scan)
                && string.Equals(scan.JournalFile, file, StringComparison.Ordinal) && scan.Count <= committed && scan.Length <= length)
            {
                if (scan.Count == committed && scan.Length == length && string.Equals(scan.HeadHash, head, StringComparison.Ordinal))
                {
                    // The records were checked when the result was cached; a cut-off journal still fails here.
                    var journalFile = new FileInfo(VaultJournalStore.GetLogPath(ctx.VaultPath, file));
                    long onDisk = journalFile.Exists ? journalFile.Length : 0;
                    if (onDisk < length)
                        throw new InvalidDataException($"Vault journal was truncated: the metadata records {length} committed bytes but the file has {onDisk}.");
                    return scan.Entry;
                }

                List<JournalEntry> tail = await VaultJournalStore.ReadRangeAsync(ctx.VaultPath, file, scan.Length, length, journalKey, vaultId, cancellationToken);
                string running = scan.HeadHash;
                long sequence = scan.Count;
                JournalEntry? found = scan.Entry;
                bool extends = true;
                foreach (JournalEntry entry in tail)
                {
                    if (entry.Sequence != sequence || !string.Equals(entry.PrevHash, running, StringComparison.Ordinal))
                    {
                        extends = false;
                        break;
                    }
                    running = ComputeJournalEntryHash(vaultId, entry);
                    sequence++;
                    if (entry.Type == SessionPolicyAction)
                        found = entry;
                }

                if (extends && sequence == committed && string.Equals(running, head, StringComparison.Ordinal))
                {
                    SessionPolicyScans[cacheKey] = new SessionPolicyScan(file, committed, head, length, found);
                    return found;
                }
            }

            List<JournalEntry> entries = await VaultJournalStore.ReadAllAsync(ctx.VaultPath, GetJournalLocation(metadata), journalKey,
                vaultId, strict: true, cancellationToken);
            ValidateJournalChain(entries, metadata);
            JournalEntry? latest = entries.LastOrDefault(item => item.Sequence < committed && item.Type == SessionPolicyAction);
            if (metadata.JournalLength is long committedLength && entries.Count == committed)
                SessionPolicyScans[cacheKey] = new SessionPolicyScan(file, committed, head, committedLength, latest);
            return latest;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(journalKey);
        }
    }
}
