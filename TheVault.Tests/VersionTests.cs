using System.Text;
using TheVault.Api;
using TheVault.Models;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>A clock the tests move by hand (retention decisions read it through VaultService.ClockOverride).</summary>
internal sealed class ManualClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
    public void Advance(TimeSpan by) => Now += by;
}

/// <summary>
/// Writing a file keeps its previous content as an earlier version (at most one per 15 minutes per user,
/// the newest 10 by default). Earlier versions can be exported and restored; they are readable only by
/// users who could read them when they were current and still can read the file.
/// </summary>
public sealed class VersionTests
{
    private static readonly TimeSpan Later = TimeSpan.FromMinutes(20);

    /// <summary>The clock is set by each test itself: an AsyncLocal set inside this helper would not flow
    /// back to the test after the helper returns.</summary>
    private static ManualClock UseClock()
    {
        var clock = new ManualClock();
        VaultService.ClockOverride.Value = clock;
        return clock;
    }

    private static async Task<TestVault> CreateAsync()
    {
        TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/docs"));
        await vault.ImportTextAsync("/root/docs/a.txt", "v1");
        return vault;
    }

    private static async Task<string> ExportVersion(VaultClient client, string vpath, int version)
    {
        using var buffer = new MemoryStream();
        await client.ExportVersionToStreamAsync(vpath, version, buffer);
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static int ObjectCount(TestVault vault) => Directory.GetFiles(Path.Combine(vault.VaultPath, "objects")).Length;

    [Fact]
    public async Task Writing_KeepsThePreviousContent()
    {
        ManualClock clock = UseClock();
        TestVault vault = await CreateAsync();
        using (vault)
        {
            using VaultClient client = vault.Client();
            clock.Advance(Later);
            await vault.WriteTextAsync("/root/docs/a.txt", "v2");
            clock.Advance(Later);
            await vault.WriteTextAsync("/root/docs/a.txt", "v3");

            VaultFileHistoryView history = await client.GetHistoryAsync("/root/docs/a.txt");

            Assert.Equal([1, 2], history.Versions.Select(version => version.Number));
            Assert.Equal("v2", await ExportVersion(client, "/root/docs/a.txt", 1));
            Assert.Equal("v1", await ExportVersion(client, "/root/docs/a.txt", 2));
            Assert.All(history.Versions, version => Assert.True(version.CanRead));
            Assert.Equal("owner", history.Versions[0].WrittenByName);
            Assert.Equal(VaultMetadata.RsaCurrentVersion, vault.ReadMetadata().Version);
        }
    }

    [Fact]
    public async Task RapidSaves_KeepOneVersionPerInterval()
    {
        ManualClock clock = UseClock();
        TestVault vault = await CreateAsync();
        using (vault)
        {
            using VaultClient client = vault.Client();
            for (int i = 2; i <= 6; i++)
            {
                clock.Advance(TimeSpan.FromMinutes(2));
                await vault.WriteTextAsync("/root/docs/a.txt", "v" + i);
            }
            Assert.Empty((await client.GetHistoryAsync("/root/docs/a.txt")).Versions);

            clock.Advance(Later);
            await vault.WriteTextAsync("/root/docs/a.txt", "v7");

            VaultFileHistoryView history = await client.GetHistoryAsync("/root/docs/a.txt");
            Assert.Single(history.Versions);
            Assert.Equal("v6", await ExportVersion(client, "/root/docs/a.txt", 1));
            Assert.Equal(2, ObjectCount(vault)); // current + one version; the rapid saves left nothing behind
        }
    }

    [Fact]
    public async Task VersionLimit_DropsTheOldest()
    {
        ManualClock clock = UseClock();
        TestVault vault = await CreateAsync();
        using (vault)
        {
            using VaultClient client = vault.Client();
            await client.SetRetentionAsync(new VaultRetentionPolicy(3, 15, 30));
            for (int i = 2; i <= 6; i++)
            {
                clock.Advance(Later);
                await vault.WriteTextAsync("/root/docs/a.txt", "v" + i);
            }

            VaultFileHistoryView history = await client.GetHistoryAsync("/root/docs/a.txt");

            Assert.Equal(3, history.Versions.Count);
            Assert.Equal("v3", await ExportVersion(client, "/root/docs/a.txt", 3));
            Assert.Equal(4, ObjectCount(vault));
            Assert.Equal(new VaultRetentionPolicy(3, 15, 30), (await client.GetRetentionAsync()).Policy);
        }
    }

    [Fact]
    public async Task Restore_MakesAnOldVersionCurrent_AndKeepsTheCurrentOne()
    {
        ManualClock clock = UseClock();
        TestVault vault = await CreateAsync();
        using (vault)
        {
            using VaultClient client = vault.Client();
            clock.Advance(Later);
            await vault.WriteTextAsync("/root/docs/a.txt", "v2");
            clock.Advance(TimeSpan.FromMinutes(1)); // within the interval: the restore still keeps v2

            await client.RestoreVersionAsync("/root/docs/a.txt", 1);

            Assert.Equal("v1", await vault.ReadTextAsync("/root/docs/a.txt"));
            VaultFileHistoryView history = await client.GetHistoryAsync("/root/docs/a.txt");
            Assert.Equal(2, history.Versions.Count);
            Assert.Equal("v2", await ExportVersion(client, "/root/docs/a.txt", 1));
            Assert.True((await client.VerifyReportAsync()).IsComplete);
        }
    }

    [Fact]
    public async Task DeleteVersion_RemovesItAndItsObject()
    {
        ManualClock clock = UseClock();
        TestVault vault = await CreateAsync();
        using (vault)
        {
            using VaultClient client = vault.Client();
            clock.Advance(Later);
            await vault.WriteTextAsync("/root/docs/a.txt", "v2");

            await client.DeleteVersionAsync("/root/docs/a.txt", 1);

            Assert.Empty((await client.GetHistoryAsync("/root/docs/a.txt")).Versions);
            Assert.Equal(1, ObjectCount(vault));
            Assert.Equal(VaultMetadata.RsaCurrentVersion, vault.ReadMetadata().Version);
        }
    }

    [Fact]
    public async Task Revoke_TakesOldVersionsAway_AndANewGrantDoesNotBringThemBack()
    {
        ManualClock clock = UseClock();
        TestVault vault = await CreateAsync();
        using (vault)
        {
            TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
            await vault.RunAsync("grant", ("vpath", "/root/docs/a.txt"), ("user-public", bob.PublicKeyPath), ("rights", "read"));
            clock.Advance(Later);
            await vault.WriteTextAsync("/root/docs/a.txt", "v2");
            using (VaultClient bobClient = vault.Client(bob))
                Assert.Equal("v1", await ExportVersion(bobClient, "/root/docs/a.txt", 1));

            await vault.RunAsync("revoke", ("vpath", "/root/docs/a.txt"), ("user", bob.PublicKeyPath));
            await vault.RunAsync("grant", ("vpath", "/root/docs/a.txt"), ("user-public", bob.PublicKeyPath), ("rights", "read"));

            using VaultClient again = vault.Client(bob);
            Assert.Equal("v2", await vault.ReadTextAsAsync(bob, "/root/docs/a.txt"));
            Assert.False((await again.GetHistoryAsync("/root/docs/a.txt")).Versions.Single().CanRead);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ExportVersion(again, "/root/docs/a.txt", 1));
            using VaultClient owner = vault.Client();
            Assert.True((await owner.GetHistoryAsync("/root/docs/a.txt")).Versions.Single().CanRead);
        }
    }

    [Fact]
    public async Task MovingAwayFromASharedFolder_TakesOldVersionsAway()
    {
        ManualClock clock = UseClock();
        TestVault vault = await CreateAsync();
        using (vault)
        {
            TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
            await vault.RunAsync("mkdir", ("vpath", "/root/private"));
            await vault.RunAsync("grant", ("vpath", "/root/docs"), ("user-public", bob.PublicKeyPath), ("rights", "read,list"));
            clock.Advance(Later);
            await vault.WriteTextAsync("/root/docs/a.txt", "v2");

            await vault.RunAsync("move", ("from", "/root/docs/a.txt"), ("to", "/root/private/a.txt"));
            await vault.RunAsync("move", ("from", "/root/private/a.txt"), ("to", "/root/docs/a.txt"));

            using VaultClient bobClient = vault.Client(bob);
            Assert.Equal("v2", await vault.ReadTextAsAsync(bob, "/root/docs/a.txt"));
            Assert.False((await bobClient.GetHistoryAsync("/root/docs/a.txt")).Versions.Single().CanRead);
        }
    }

    [Fact]
    public async Task NewReaders_SeeOnlyNewVersions()
    {
        ManualClock clock = UseClock();
        TestVault vault = await CreateAsync();
        using (vault)
        {
            clock.Advance(Later);
            await vault.WriteTextAsync("/root/docs/a.txt", "v2");
            TestVault.UserKey carol = await vault.CreateUserKeyAsync("carol");
            await vault.RunAsync("grant", ("vpath", "/root/docs/a.txt"), ("user-public", carol.PublicKeyPath), ("rights", "read,write"));
            clock.Advance(Later);
            await vault.WriteTextAsync("/root/docs/a.txt", "v3");

            using VaultClient client = vault.Client(carol);
            VaultFileHistoryView history = await client.GetHistoryAsync("/root/docs/a.txt");

            Assert.Equal([true, false], history.Versions.Select(version => version.CanRead)); // v2 yes (after the grant), v1 no
        }
    }

    [Fact]
    public async Task Versions_SurviveRepairAndPasswordChange()
    {
        ManualClock clock = UseClock();
        TestVault vault = await CreateAsync();
        using (vault)
        {
            clock.Advance(Later);
            await vault.WriteTextAsync("/root/docs/a.txt", "v2");
            using (VaultClient client = vault.Client())
                await new VaultToolkit().RepairVaultReportAsync(new VaultConnectionOptions(vault.VaultPath, TestVault.Password, vault.KeyPath, TestVault.Password));

            await vault.RunAsync("change-password", ("new-pass", "a new password"));
            using VaultClient after = new(new VaultConnectionOptions(vault.VaultPath, "a new password", vault.KeyPath, TestVault.Password));

            Assert.Equal("v1", await ExportVersion(after, "/root/docs/a.txt", 1));
            VaultVerificationReport report = await after.VerifyReportAsync();
            Assert.Equal(1, report.VersionsChecked);
            Assert.Equal(1, report.VersionsAuthenticated);
        }
    }
}
