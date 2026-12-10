using System.Text;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// Crash behaviour of the append-only journal: a torn trailing record (crash mid-append) must not break
/// later writes, and a journal that cannot be extended must not damage the rest of the vault state.
/// </summary>
public sealed class JournalCrashTests
{
    private static string JournalPath(TestVault vault) => Path.Combine(vault.VaultPath, "journal", "journal.log");

    [Fact]
    public async Task TornTrailingRecord_IsCutOff_AndLaterWritesAndVerifySucceed()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/a"));

        // A crash tore the next append mid-record: bytes written, no newline, metadata not yet updated.
        await File.AppendAllTextAsync(JournalPath(vault), "{\"algorithm\":\"AES-256-GCM-SIV\",\"nonceBase64\":\"AAAA", Encoding.UTF8);

        await vault.RunAsync("mkdir", ("vpath", "/root/b"));
        await vault.RunAsync("mkdir", ("vpath", "/root/c"));

        List<string> report = await vault.RunAsync("verify");
        Assert.Contains(report, line => line.StartsWith("Journal integrity OK: 3 entries", StringComparison.Ordinal));
        List<string> listing = await vault.RunAsync("ls", ("vpath", "/root"));
        Assert.Equal(3, listing.Count(line => line.Contains("<DIR>", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task UnextendableJournal_RejectsWrite_WithoutTouchingState()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/first"));
        await vault.RunAsync("mkdir", ("vpath", "/root/second"));

        // Drop the last anchored record: the chain can no longer be extended.
        string path = JournalPath(vault);
        string[] lines = (await File.ReadAllLinesAsync(path, Encoding.UTF8)).Where(line => line.Length > 0).ToArray();
        await File.WriteAllLinesAsync(path, lines.Take(lines.Length - 1), Encoding.UTF8);

        await Assert.ThrowsAsync<InvalidDataException>(() => vault.RunAsync("mkdir", ("vpath", "/root/third")));

        // The refused write must not have written index/segments: reads keep working, no manifest error.
        List<string> listing = await vault.RunAsync("ls", ("vpath", "/root"));
        Assert.Contains(listing, line => line.EndsWith("first", StringComparison.Ordinal));
        Assert.DoesNotContain(listing, line => line.EndsWith("third", StringComparison.Ordinal));
    }

    [Fact]
    public async Task FindCompleteRecordsLength_StopsAtLastNewline()
    {
        string file = Path.Combine(Path.GetTempPath(), "thevault-tests", Guid.NewGuid().ToString("N") + ".log");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        try
        {
            string content = new string('x', 5000) + "\n" + new string('y', 9000) + "\nTORN";
            await File.WriteAllTextAsync(file, content, Encoding.ASCII);
            await using FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.None, 4096, FileOptions.Asynchronous);
            Assert.Equal(content.Length - "TORN".Length, await Services.VaultJournalStore.FindCompleteRecordsLengthAsync(stream, CancellationToken.None));
        }
        finally
        {
            File.Delete(file);
        }
    }
}
