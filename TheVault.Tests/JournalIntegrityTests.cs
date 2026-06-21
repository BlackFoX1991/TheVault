using System.Text;
using Xunit;

namespace TheVault.Tests;

public sealed class JournalIntegrityTests
{
    private static string JournalPath(TestVault vault) => Path.Combine(vault.VaultPath, "journal", "journal.log");

    private static async Task<TestVault> CreateVaultWithTwoJournalEntriesAsync()
    {
        TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/first"));
        await vault.RunAsync("mkdir", ("vpath", "/root/second"));
        return vault;
    }

    [Fact]
    public async Task TamperedJournalRecord_FailsVerification()
    {
        using TestVault vault = await CreateVaultWithTwoJournalEntriesAsync();
        string path = JournalPath(vault);

        string[] lines = await File.ReadAllLinesAsync(path, Encoding.UTF8);
        Assert.True(lines.Length >= 2, "Expected at least two journal records.");

        // Corrupt a NON-final record: a torn final line is tolerated, an inner one is tampering.
        char[] chars = lines[0].ToCharArray();
        int mid = chars.Length / 2;
        chars[mid] = chars[mid] == 'A' ? 'B' : 'A';
        lines[0] = new string(chars);
        await File.WriteAllLinesAsync(path, lines, Encoding.UTF8);

        await Assert.ThrowsAsync<InvalidDataException>(() => vault.RunAsync("verify"));
    }

    [Fact]
    public async Task TruncatedJournal_FailsVerification()
    {
        using TestVault vault = await CreateVaultWithTwoJournalEntriesAsync();
        string path = JournalPath(vault);

        string[] lines = (await File.ReadAllLinesAsync(path, Encoding.UTF8))
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .ToArray();
        Assert.True(lines.Length >= 2);

        // Drop the last anchored record; the MAC-protected anchor still counts it -> truncation.
        await File.WriteAllLinesAsync(path, lines.Take(lines.Length - 1), Encoding.UTF8);

        await Assert.ThrowsAsync<InvalidDataException>(() => vault.RunAsync("verify"));
    }
}
