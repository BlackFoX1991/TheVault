using TheVault.Api;
using TheVault.Models;
using TheVault.Vfs;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// New names must be exportable to every file system: no reserved Windows device names, no trailing dot
/// or space, and no second entry in a folder whose name differs only in upper and lower case. Names that
/// already exist stay reachable.
/// </summary>
public sealed class NamePolicyTests
{
    [Theory]
    [InlineData("/root/CON")]
    [InlineData("/root/nul.txt")]
    [InlineData("/root/Com1.log")]
    [InlineData("/root/LPT9")]
    [InlineData("/root/aux .txt")]
    [InlineData("/root/CONOUT$")]
    [InlineData("/root/name.")]
    [InlineData("/root/name. ")]
    public void ValidateNewName_RejectsNamesWindowsCannotStore(string path)
    {
        Assert.Throws<ArgumentException>(() => VfsPath.ValidateNewName(path));
    }

    [Theory]
    [InlineData("/root/CONSOLE")]
    [InlineData("/root/console.txt")]
    [InlineData("/root/COM10")]
    [InlineData("/root/.hidden")]
    [InlineData("/root/a.b.c")]
    [InlineData("/root/nul-device.txt")]
    public void ValidateNewName_AcceptsOrdinaryNames(string path)
    {
        VfsPath.ValidateNewName(path);
    }

    [Fact]
    public async Task Mkdir_RefusesReservedNames()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => vault.RunAsync("mkdir", ("vpath", "/root/PRN")));
        await Assert.ThrowsAsync<ArgumentException>(() => vault.RunAsync("mkdir", ("vpath", "/root/folder.")));
    }

    [Fact]
    public async Task CaseOnlyTwins_AreRefused_ForImportMkdirMoveAndCopy()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/Docs"));
        await vault.ImportTextAsync("/root/Docs/Readme.md", "readme");
        await vault.ImportTextAsync("/root/other.txt", "other");

        await Assert.ThrowsAsync<InvalidOperationException>(() => vault.ImportTextAsync("/root/Docs/README.md", "twin"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => vault.RunAsync("mkdir", ("vpath", "/root/docs")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => vault.RunAsync("move", ("from", "/root/other.txt"), ("to", "/root/Docs/readme.md")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => vault.RunAsync("copy", ("from", "/root/other.txt"), ("to", "/root/Docs/README.MD")));
        Assert.Equal("readme", await vault.ReadTextAsync("/root/Docs/Readme.md"));
    }

    [Fact]
    public async Task ChangingOnlyTheCaseOfAName_IsAllowed()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.ImportTextAsync("/root/readme.md", "readme");

        await vault.RunAsync("move", ("from", "/root/readme.md"), ("to", "/root/README.md"));

        Assert.Equal("readme", await vault.ReadTextAsync("/root/README.md"));
    }

    [Fact]
    public async Task WorkspaceChanges_ReportACaseOnlyTwin_AsConflict()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.ImportTextAsync("/root/notes.txt", "notes");
        using VaultClient client = vault.Client();
        string source = Path.Combine(vault.Root, "upload.txt");
        await File.WriteAllTextAsync(source, "upload");

        IReadOnlyList<VaultChangeResult> results = await client.ApplyChangesAsync(
        [
            VaultChange.WriteFile("/root/NOTES.txt", source, null),
            VaultChange.CreateDirectory("/root/Notes.TXT")
        ]);

        Assert.All(results, result => Assert.Equal(VaultChangeStatus.Conflict, result.Status));
        Assert.Equal("notes", await vault.ReadTextAsync("/root/notes.txt"));
    }

    [Fact]
    public async Task RestoreFromTrash_AvoidsACaseOnlyTwin()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        using VaultClient client = vault.Client();
        await vault.ImportTextAsync("/root/plan.txt", "old plan");
        await vault.RunAsync("delete", ("vpath", "/root/plan.txt"));
        await vault.ImportTextAsync("/root/Plan.txt", "new plan");

        string restored = await client.RestoreFromTrashAsync(Assert.Single(await client.GetTrashAsync()).Id);

        Assert.Equal("/root/plan (restored).txt", restored);
        Assert.Equal("old plan", await vault.ReadTextAsync(restored));
        Assert.Equal("new plan", await vault.ReadTextAsync("/root/Plan.txt"));
    }

    [Fact]
    public async Task BatchImport_RefusesTwoSourcesThatDifferOnlyInCase()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        using VaultClient client = vault.Client();
        string first = Path.Combine(vault.Root, "one", "Report.txt");
        string second = Path.Combine(vault.Root, "two", "report.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(first)!);
        Directory.CreateDirectory(Path.GetDirectoryName(second)!);
        await File.WriteAllTextAsync(first, "first");
        await File.WriteAllTextAsync(second, "second");

        await Assert.ThrowsAnyAsync<InvalidOperationException>(() => client.ImportManyAsync([first, second], "/root"));

        Assert.DoesNotContain((await client.GetSnapshotAsync("/root")).Entries, entry => entry.Path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task GrantOnAFile_NeedsReadOrWrite()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        await vault.ImportTextAsync("/root/a.txt", "alpha");

        // A file keeps rights only in its key slot; "list" alone would be reported as granted and then lost.
        await Assert.ThrowsAsync<ArgumentException>(() =>
            vault.RunAsync("grant", ("vpath", "/root/a.txt"), ("user-public", bob.PublicKeyPath), ("rights", "list")));

        await vault.RunAsync("grant", ("vpath", "/root/a.txt"), ("user-public", bob.PublicKeyPath), ("rights", "read"));
        Assert.Equal("alpha", await vault.ReadTextAsAsync(bob, "/root/a.txt"));
    }
}
