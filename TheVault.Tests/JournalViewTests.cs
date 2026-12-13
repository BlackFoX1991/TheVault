using TheVault.Api;
using TheVault.Models;
using Xunit;

namespace TheVault.Tests;

/// <summary>The audit journal as the log view shows it: entries with author, details and signature state,
/// filters, the chain state, and CSV export.</summary>
public sealed class JournalViewTests
{
    private static async Task<TestVault> CreateAsync()
    {
        TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/docs"));
        await vault.ImportTextAsync("/root/docs/a.txt", "a");
        await vault.RunAsync("move", ("from", "/root/docs/a.txt"), ("to", "/root/docs/b.txt"));
        await vault.ImportTextAsync("/root/other.txt", "o");
        return vault;
    }

    [Fact]
    public async Task Entries_ShowAuthorDetailsAndSignature_NewestFirst()
    {
        using TestVault vault = await CreateAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        await vault.RunAsync("grant", ("vpath", "/root/docs"), ("user-public", bob.PublicKeyPath), ("rights", "read,list"));
        using VaultClient client = vault.Client();

        VaultJournalView view = await client.GetJournalAsync();

        Assert.True(view.ChainValid);
        Assert.Equal(view.TotalEntries, view.Entries.Count);
        Assert.Equal("grant", view.Entries[0].Type);
        Assert.Equal(view.Entries.Select(entry => entry.Sequence).OrderByDescending(sequence => sequence), view.Entries.Select(entry => entry.Sequence));
        Assert.All(view.Entries, entry => Assert.True(entry.SignatureValid));
        Assert.All(view.Entries, entry => Assert.Equal("owner", entry.ActorName));
        VaultJournalEntryView move = view.Entries.Single(entry => entry.Type == "move");
        Assert.Equal("/root/docs/a.txt → /root/docs/b.txt", move.Summary);
        Assert.StartsWith("bob", view.Entries[0].Details["user"]); // the registered name, not the key id
    }

    [Fact]
    public async Task Filters_Combine()
    {
        using TestVault vault = await CreateAsync();
        using VaultClient client = vault.Client();

        VaultJournalView docs = await client.GetJournalAsync(new VaultJournalQuery(Path: "/root/docs"));
        VaultJournalView imports = await client.GetJournalAsync(new VaultJournalQuery(Type: "import"));
        VaultJournalView newest = await client.GetJournalAsync(new VaultJournalQuery(Limit: 2));
        VaultJournalView future = await client.GetJournalAsync(new VaultJournalQuery(Since: DateTimeOffset.UtcNow.AddDays(1)));
        VaultJournalView past = await client.GetJournalAsync(new VaultJournalQuery(Until: DateTimeOffset.UtcNow.AddDays(-1)));
        VaultJournalView byName = await client.GetJournalAsync(new VaultJournalQuery(User: "owner"));

        Assert.All(docs.Entries, entry => Assert.StartsWith("/root/docs", entry.Path));
        Assert.Contains(docs.Entries, entry => entry.Path == "/root/docs");
        Assert.DoesNotContain(docs.Entries, entry => entry.Path == "/root/other.txt");
        Assert.Equal(2, imports.Entries.Count);
        Assert.Equal(2, newest.Entries.Count);
        Assert.Empty(future.Entries);
        Assert.Empty(past.Entries);
        Assert.Equal(byName.TotalEntries, byName.Entries.Count);
    }

    [Fact]
    public async Task TruncatedJournal_IsReported_AndTheRestStillShows()
    {
        using TestVault vault = await CreateAsync();
        string journal = Directory.GetFiles(Path.Combine(vault.VaultPath, "journal"), "*.log").Single();
        byte[] bytes = File.ReadAllBytes(journal);
        int cut = Array.LastIndexOf(bytes, (byte)'\n', bytes.Length - 2) + 1; // drop the last record
        File.WriteAllBytes(journal, bytes[..cut]);
        using VaultClient client = vault.Client();

        VaultJournalView view = await client.GetJournalAsync();

        Assert.False(view.ChainValid);
        Assert.Contains("truncated", view.ChainMessage, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(view.Entries);
    }

    [Fact]
    public void Csv_EscapesSeparatorsAndDefusesFormulas()
    {
        var details = new Dictionary<string, string> { ["size"] = "12" };
        var view = new VaultJournalView(
        [
            new VaultJournalEntryView(2, "2026-12-01T10:00:00Z", "write", "/root/a,b.txt", "id1", "Bob \"B\"", details, true),
            new VaultJournalEntryView(1, "2026-12-01T09:00:00Z", "import", "=cmd|' /c calc'!A0", "id2", null, details, false),
        ], true, null, 2);

        string[] lines = view.ToCsv().Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal("Sequence,TimeUtc,User,UserId,Action,Path,Details,SignatureValid", lines[0]);
        Assert.Equal("2,2026-12-01T10:00:00Z,\"Bob \"\"B\"\"\",id1,write,\"/root/a,b.txt\",size 12,true", lines[1]);
        Assert.Equal("1,2026-12-01T09:00:00Z,,id2,import,'=cmd|' /c calc'!A0,size 12,false", lines[2]);
    }
}
