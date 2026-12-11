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

        byte[] journalKey = CryptoService.DeriveSubKey(ctx.VaultKey, VaultJournalStore.GetJournalKeyInfo(ctx.Metadata.VaultId));
        try
        {
            List<JournalEntry> entries = await VaultJournalStore.ReadAllAsync(ctx.VaultPath, GetJournalLocation(ctx.Metadata), journalKey,
                ctx.Metadata.VaultId, strict: true, cancellationToken);
            long committed = ctx.Metadata.JournalCount!.Value;
            ValidateJournalChain(entries, ctx.Metadata);
            JournalEntry? entry = entries.LastOrDefault(item => item.Sequence < committed && item.Type == SessionPolicyAction);
            if (entry is null)
                return VaultSessionPolicy.Default;

            using VaultIdentity owner = VaultIdentity.ImportPublicKey(ctx.Metadata.OwnerPublicPem);
            if (entry.ActorId != ctx.Metadata.OwnerId || !owner.Verify(BuildJournalSigningPayload(ctx.Metadata.VaultId, entry), entry.SignatureBase64))
                throw new InvalidDataException("Invalid signature on the vault session policy.");

            VaultSessionPolicy? policy = JsonSerializer.Deserialize<VaultSessionPolicy>(entry.OperationJson, JsonOptions.Compact);
            return policy is { IsValid: true } ? policy : throw new InvalidDataException("Invalid vault session policy.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(journalKey);
        }
    }
}
