using System.Text.RegularExpressions;
using TheVault.Models;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// verify / verify --repair and import return structured results, so the API and the GUI no longer
/// parse English status lines; security warnings are carried in the report and raised as an event.
/// </summary>
public sealed class VerificationReportTests
{
    private static async Task<VaultVerificationReport> VerifyReportAsync(TestVault vault, params (string Key, string Value)[] options)
    {
        using IDisposable quiet = VaultOutput.Redirect(_ => { });
        return await new VaultService().VerifyReportAsync(vault.Cli("verify", options));
    }

    private static async Task<VaultVerificationReport> VerifyReportAsAsync(TestVault vault, TestVault.UserKey user)
    {
        using IDisposable quiet = VaultOutput.Redirect(_ => { });
        return await new VaultService().VerifyReportAsync(vault.CliAs(user, "verify"));
    }

    [Fact]
    public async Task Verify_ReportsCountsAndGeneration()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/docs"));
        await vault.ImportTextAsync("/docs/a.txt", "alpha");
        VaultVerificationReport before = await VerifyReportAsync(vault);
        await vault.ImportTextAsync("/docs/b.txt", "beta");

        VaultVerificationReport report = await VerifyReportAsync(vault);

        Assert.Equal(VaultVerificationOutcome.Verified, report.Outcome);
        Assert.True(report.StateManifestChecked);
        Assert.Equal(before.Generation + 1, report.Generation); // one commit in between
        Assert.Equal(2, report.FilesAuthenticated);
        Assert.Equal(0, report.FilesPresenceOnly);
        Assert.True(report.IsComplete);
        Assert.Equal((await vault.GetOverviewAsync()).JournalCount, report.JournalEntries);
        Assert.Equal(before.JournalEntries + 1, report.JournalEntries);
        Assert.Equal(before.NodeCount + 1, report.NodeCount);
        Assert.Empty(report.Warnings);
    }

    [Fact]
    public async Task Verify_WithoutReadPermission_IsPartial()
    {
        using TestVault vault = TestVault.CreateFromFixture("v0.8");

        // Bob may read /root/shared only; the other files are checked for presence.
        VaultVerificationReport report = await VerifyReportAsAsync(vault, vault.FixtureBob);

        Assert.Equal(VaultVerificationOutcome.Verified, report.Outcome);
        Assert.True(report.FilesPresenceOnly > 0);
        Assert.True(report.FilesAuthenticated > 0);
        Assert.False(report.IsComplete);
    }

    [Fact]
    public async Task Repair_OnLayout2_CleansAndNeverReblesses()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.ImportTextAsync("/a.txt", "alpha");
        long generation = (await VerifyReportAsync(vault)).Generation;
        // The files of the state before the last commit, which a commit keeps for one more commit.
        int previousState = vault.StateFilesOnDisk().Count(file => !vault.CommittedStateFiles().Contains(file));
        File.WriteAllText(Path.Combine(vault.VaultPath, "segments", "leftover.seg.tmp-1234"), "x");
        File.WriteAllText(Path.Combine(vault.VaultPath, "objects", new string('a', 32) + ".blob"), "orphan");

        VaultVerificationReport report = await VerifyReportAsync(vault, ("repair", "true"));

        Assert.Equal(VaultVerificationOutcome.Cleaned, report.Outcome);
        Assert.Equal(generation, report.Generation);
        Assert.Equal(generation, (await VerifyReportAsync(vault)).Generation);
        Assert.Equal(1 + previousState, report.RemovedStateFiles);
        Assert.Equal(1, report.RemovedObjects);
        HashSet<string> committed = vault.CommittedStateFiles();
        Assert.DoesNotContain(vault.StateFilesOnDisk(), file => !committed.Contains(file));
    }

    [Fact]
    public async Task Repair_OnLegacyVault_ReportsTheRebuiltManifest()
    {
        using TestVault vault = TestVault.CreateFromFixture("v0.8");
        long generation = (await VerifyReportAsync(vault)).Generation;

        VaultVerificationReport report = await VerifyReportAsync(vault, ("repair", "true"));

        Assert.Equal(VaultVerificationOutcome.ManifestRebuilt, report.Outcome);
        Assert.Equal(generation + 1, report.Generation);
        Assert.True(report.SegmentCount > 0);
    }

    [Fact]
    public async Task UnverifiableAnchor_IsCarriedInTheReportAndRaised()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.ImportTextAsync("/a.txt", "alpha");
        string anchorPath = Path.ChangeExtension(vault.KeyPath, null) + ".anchors.json";
        Assert.True(File.Exists(anchorPath), anchorPath);
        string zeros = Convert.ToBase64String(new byte[32]);
        File.WriteAllText(anchorPath, Regex.Replace(File.ReadAllText(anchorPath),
            "(\"macBase64\"\\s*:\\s*\")[^\"]*\"", "${1}" + zeros + "\"", RegexOptions.IgnoreCase));

        List<string> raised = new();
        void OnWarning(string message)
        {
            lock (raised)
            {
                if (message.Contains(anchorPath, StringComparison.Ordinal))
                    raised.Add(message);
            }
        }

        VaultOutput.WarningRaised += OnWarning;
        VaultVerificationReport report;
        try
        {
            report = await VerifyReportAsync(vault);
        }
        finally
        {
            VaultOutput.WarningRaised -= OnWarning;
        }

        string warning = Assert.Single(report.Warnings, w => w.Contains("anti-rollback anchor", StringComparison.Ordinal));
        Assert.Contains(anchorPath, warning, StringComparison.Ordinal);
        Assert.NotEmpty(raised);
    }

    [Fact]
    public void WarningCollectors_NestAndIgnoreThrowingListeners()
    {
        static void Throwing(string _) => throw new InvalidOperationException("listener bug");
        List<string> written = new();
        VaultOutput.WarningRaised += Throwing;
        try
        {
            using IDisposable sink = VaultOutput.Redirect(written.Add);
            using VaultOutput.WarningCollector outer = VaultOutput.CollectWarnings();
            VaultOutput.Warn("first");
            using (VaultOutput.WarningCollector inner = VaultOutput.CollectWarnings())
            {
                VaultOutput.Warn("second");
                Assert.Equal(["second"], inner.ToList());
            }

            VaultOutput.Warn("third");
            Assert.Equal(["first", "second", "third"], outer.ToList());
            Assert.Equal(["WARNING: first", "WARNING: second", "WARNING: third"], written);
        }
        finally
        {
            VaultOutput.WarningRaised -= Throwing;
        }
    }

    [Fact]
    public async Task Import_ReturnsTheResolvedVaultPath()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/docs"));
        string source = Path.Combine(vault.Root, "note.txt");
        File.WriteAllText(source, "hello");

        string resolved;
        using (VaultOutput.Redirect(_ => { }))
        {
            // An existing folder as target: the file lands inside it under its own name.
            resolved = await new VaultService().ImportFileAsync(vault.Cli("import", ("src", source), ("vpath", "/docs")));
        }

        Assert.Equal("/docs/note.txt", resolved);
        Assert.Equal("hello", await vault.ReadTextAsync("/docs/note.txt"));
    }
}
