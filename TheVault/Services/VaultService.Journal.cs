using System.Globalization;

namespace TheVault.Services;

public sealed partial class VaultService
{
    /// <summary>
    /// The audit journal for display: every entry with its author, its details and whether its signature
    /// verifies, plus whether the hash chain is intact. Unlike <c>verify</c> it does not stop at the first
    /// problem: a damaged chain or entry is reported, the readable entries are still listed.
    /// </summary>
    public async Task<VaultJournalView> GetJournalAsync(CommandLine cli, VaultJournalQuery? query = null, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);

        bool chainValid = true;
        string? chainMessage = null;
        List<JournalEntry> entries;
        byte[] journalKey = CryptoService.DeriveSubKey(ctx.VaultKey, VaultJournalStore.GetJournalKeyInfo(ctx.Metadata.VaultId));
        try
        {
            try
            {
                entries = await VaultJournalStore.ReadAllAsync(ctx.VaultPath, GetJournalLocation(ctx.Metadata), journalKey, ctx.Metadata.VaultId,
                    strict: true, cancellationToken);
            }
            catch (InvalidDataException ex)
            {
                chainValid = false;
                chainMessage = ex.Message;
                entries = await VaultJournalStore.ReadAllAsync(ctx.VaultPath, GetJournalLocation(ctx.Metadata), journalKey, ctx.Metadata.VaultId,
                    strict: false, cancellationToken);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(journalKey);
        }

        bool chained = IsChainedJournal(ctx.Metadata);
        if (chainValid && chained)
        {
            try { ValidateJournalChain(entries, ctx.Metadata); }
            catch (InvalidDataException ex)
            {
                chainValid = false;
                chainMessage = ex.Message;
            }
        }

        query ??= new VaultJournalQuery();
        string? userId = query.User is null ? null : ResolveJournalUser(ctx, query.User);
        string? pathFilter = query.Path is null ? null : VfsPath.Normalize(query.Path);
        var views = new List<VaultJournalEntryView>();
        var identities = new Dictionary<string, VaultIdentity?>(StringComparer.Ordinal);
        try
        {
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                JournalEntry entry = entries[i];
                if (!Matches(entry, query, userId, pathFilter))
                    continue;
                views.Add(new VaultJournalEntryView(chained ? entry.Sequence : i + 1, entry.TimeUtc, entry.Type, entry.Path, entry.ActorId,
                    UserName(ctx, entry.ActorId), JournalDetails(ctx, entry.OperationJson), SignatureValid(ctx, entry, chained, identities)));
                if (query.Limit is int limit && views.Count >= limit)
                    break;
            }
        }
        finally
        {
            foreach (VaultIdentity? identity in identities.Values)
                identity?.Dispose();
        }
        return new VaultJournalView(views, chainValid, chainMessage, entries.Count);
    }

    private static bool Matches(JournalEntry entry, VaultJournalQuery query, string? userId, string? pathFilter)
    {
        if (query.Type is { Length: > 0 } type && !string.Equals(entry.Type, type, StringComparison.OrdinalIgnoreCase))
            return false;
        if (userId is not null && !string.Equals(entry.ActorId, userId, StringComparison.OrdinalIgnoreCase))
            return false;
        if (pathFilter is not null && !(entry.Path == pathFilter || VfsPath.IsChildOf(entry.Path, pathFilter) || pathFilter == "/"))
            return false;
        if ((query.Since is not null || query.Until is not null) &&
            DateTimeOffset.TryParse(entry.TimeUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset time))
        {
            if (time < query.Since || time > query.Until)
                return false;
        }
        return true;
    }

    private static string ResolveJournalUser(VaultContext ctx, string reference)
    {
        string trimmed = reference.Trim();
        if (ctx.Index.Users.ContainsKey(trimmed))
            return trimmed;
        List<string> named = ctx.Index.Users.Values.Where(user => string.Equals(user.Name, trimmed, StringComparison.OrdinalIgnoreCase))
            .Select(user => user.Id).ToList();
        return named.Count == 1 ? named[0] : trimmed;
    }

    private static bool SignatureValid(VaultContext ctx, JournalEntry entry, bool chained, Dictionary<string, VaultIdentity?> identities)
    {
        try
        {
            string? publicPem = ResolveJournalActorPublicPem(ctx.Index, ctx.Metadata, entry.ActorId);
            if (string.IsNullOrWhiteSpace(publicPem))
                return false;
            if (!identities.TryGetValue(publicPem, out VaultIdentity? identity))
            {
                identity = VaultIdentity.ImportPublicKey(publicPem);
                identities[publicPem] = identity;
            }
            string signed = chained ? BuildJournalSigningPayload(ctx.Metadata.VaultId, entry) : entry.OperationJson;
            return identity is not null && identity.Verify(signed, entry.SignatureBase64);
        }
        catch (Exception ex) when (ex is CryptographicException or InvalidDataException or FormatException)
        {
            return false;
        }
    }

    /// <summary>The operation's fields for display, user ids replaced by names; type, path and internal
    /// object names are left out.</summary>
    private static IReadOnlyDictionary<string, string> JournalDetails(VaultContext ctx, string operationJson)
    {
        var details = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            using JsonDocument document = JsonDocument.Parse(operationJson);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return details;
            foreach (JsonProperty property in document.RootElement.EnumerateObject())
            {
                string name = property.Name;
                if (name is "type" or "path" or "objectName" or "objectBindingId" or "id")
                    continue;
                string value = property.Value.ValueKind switch
                {
                    JsonValueKind.String => property.Value.GetString() ?? "",
                    JsonValueKind.Array => string.Join(",", property.Value.EnumerateArray().Select(item => item.ToString())),
                    _ => property.Value.ToString()
                };
                if (name.Equals("userId", StringComparison.OrdinalIgnoreCase) || name.Equals("user", StringComparison.OrdinalIgnoreCase))
                {
                    name = "user";
                    value = UserName(ctx, value) ?? value;
                }
                details[name] = value;
            }
        }
        catch (JsonException) { }
        return details;
    }

    /// <summary>CLI <c>log [--since] [--until] [--user] [--vpath] [--type] [--limit] [--format table|csv]</c>.</summary>
    public void Log(CommandLine cli)
    {
        static DateTimeOffset? Date(string? value, string name) => value is null ? null
            : DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out DateTimeOffset date) ? date
            : throw new ArgumentException($"--{name} must be a date, e.g. 2026-12-01 or 2026-12-01T14:00.");
        int? limit = cli.Get("limit") is { } text ? int.TryParse(text, out int number) && number > 0 ? number : throw new ArgumentException("--limit must be a positive number.") : null;
        var query = new VaultJournalQuery(Date(cli.Get("since"), "since"), Date(cli.Get("until"), "until"), cli.Get("user"), cli.Get("vpath"), cli.Get("type"), limit);
        VaultJournalView view = GetJournalAsync(cli, query).GetAwaiter().GetResult();
        if (string.Equals(cli.Get("format"), "csv", StringComparison.OrdinalIgnoreCase))
        {
            VaultOutput.Write(view.ToCsv().TrimEnd('\r', '\n'));
            return;
        }
        foreach (VaultJournalEntryView entry in view.Entries)
            VaultOutput.Write($"{entry.Sequence,6}  {entry.TimeUtc}  {entry.ActorName ?? entry.ActorId[..Math.Min(12, entry.ActorId.Length)],-12}  {entry.Type,-16}  {entry.Path}  {entry.Summary}{(entry.SignatureValid ? "" : "  [INVALID SIGNATURE]")}");
        VaultOutput.Write(view.ChainValid
            ? $"{view.Entries.Count} of {view.TotalEntries} entries shown; chain intact."
            : $"{view.Entries.Count} of {view.TotalEntries} entries shown; CHAIN DAMAGED: {view.ChainMessage}");
    }
}
