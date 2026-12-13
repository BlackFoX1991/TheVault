using System.Globalization;

namespace TheVault.Models;

/// <summary>Which journal entries to return. All conditions combine; <c>null</c> means no restriction.</summary>
/// <param name="Path">An entry matches when its path is this path or lies below it.</param>
/// <param name="User">A user id or name.</param>
/// <param name="Limit">The newest N matching entries.</param>
public sealed record VaultJournalQuery(DateTimeOffset? Since = null, DateTimeOffset? Until = null, string? User = null, string? Path = null,
    string? Type = null, int? Limit = null);

/// <summary>One journal entry for display.</summary>
/// <param name="Details">The operation's fields (from, to, size, user, rights …) without type and path.</param>
/// <param name="SignatureValid">Whether the entry's signature verifies against its author's public key.</param>
public sealed record VaultJournalEntryView(long Sequence, string TimeUtc, string Type, string Path, string ActorId, string? ActorName,
    IReadOnlyDictionary<string, string> Details, bool SignatureValid)
{
    /// <summary>The details as one line, e.g. "from /a → /b" or "size 120".</summary>
    public string Summary => string.Join(", ", Details.Select(detail => detail.Key switch
    {
        "from" when Details.ContainsKey("to") => $"{detail.Value} → {Details["to"]}",
        "to" when Details.ContainsKey("from") => null,
        _ => $"{detail.Key} {detail.Value}"
    }).Where(text => text is not null));
}

/// <summary>Journal entries (newest first) plus the state of the chain that links them.</summary>
/// <param name="ChainValid">False when entries are missing, reordered or the log is damaged.</param>
public sealed record VaultJournalView(IReadOnlyList<VaultJournalEntryView> Entries, bool ChainValid, string? ChainMessage, int TotalEntries)
{
    /// <summary>The entries as CSV (RFC 4180). Cells that a spreadsheet would run as a formula are prefixed
    /// with an apostrophe.</summary>
    public string ToCsv()
    {
        var csv = new StringBuilder("Sequence,TimeUtc,User,UserId,Action,Path,Details,SignatureValid\r\n");
        foreach (VaultJournalEntryView entry in Entries)
        {
            csv.AppendJoin(',', new[]
            {
                entry.Sequence.ToString(CultureInfo.InvariantCulture), entry.TimeUtc, entry.ActorName ?? "", entry.ActorId, entry.Type,
                entry.Path, entry.Summary, entry.SignatureValid ? "true" : "false"
            }.Select(Cell)).Append("\r\n");
        }
        return csv.ToString();
    }

    private static string Cell(string value)
    {
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0]))
            value = "'" + value;
        return value.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }
}
