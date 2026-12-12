using System.Text;
using TheVault.Api;
using TheVault.Models;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// The building blocks for handing vault files to Windows and for workspaces: a consistent snapshot of a
/// subtree (rights and revisions), decrypting a file into a stream, and the export plan that turns a
/// selection into the flat list a drop target receives.
/// </summary>
public sealed class SnapshotAndStreamTests
{
    private static async Task<TestVault> CreateTreeAsync()
    {
        TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/project"));
        await vault.RunAsync("mkdir", ("vpath", "/root/project/src"));
        await vault.ImportTextAsync("/root/project/readme.md", "# readme");
        await vault.ImportTextAsync("/root/project/src/main.cs", "class Main {}");
        return vault;
    }

    [Fact]
    public async Task Snapshot_ListsTheSubtreeWithRights()
    {
        using TestVault vault = await CreateTreeAsync();
        using VaultClient client = vault.Client();

        VaultSnapshot snapshot = await client.GetSnapshotAsync("/root/project");

        Assert.Equal("/root/project", snapshot.RootPath);
        Assert.Equal(["/root/project", "/root/project/readme.md", "/root/project/src", "/root/project/src/main.cs"],
            snapshot.Entries.Select(entry => entry.Path).Order(StringComparer.Ordinal));
        VaultSnapshotEntry file = snapshot.Entries.Single(entry => entry.Path == "/root/project/src/main.cs");
        Assert.True(file.CanRead && file.CanWrite && file.CanDelete);
        Assert.Equal(13, file.Size);
        Assert.True(snapshot.Entries.Single(entry => entry.Path == "/root/project/src").CanCreate);
    }

    [Fact]
    public async Task Revision_ChangesOnWrite_ButNotOnMoveOrGrant()
    {
        using TestVault vault = await CreateTreeAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        using VaultClient client = vault.Client();
        string Revision(VaultSnapshot snapshot, string path) => snapshot.Entries.Single(entry => entry.Path == path).Revision;

        string initial = Revision(await client.GetSnapshotAsync("/root/project"), "/root/project/readme.md");
        await vault.RunAsync("grant", ("vpath", "/root/project/readme.md"), ("user-public", bob.PublicKeyPath), ("rights", "read"));
        string afterGrant = Revision(await client.GetSnapshotAsync("/root/project"), "/root/project/readme.md");
        await vault.RunAsync("move", ("from", "/root/project/readme.md"), ("to", "/root/project/src/readme.md"));
        string afterMove = Revision(await client.GetSnapshotAsync("/root/project"), "/root/project/src/readme.md");
        await vault.WriteTextAsync("/root/project/src/readme.md", "# changed");
        string afterWrite = Revision(await client.GetSnapshotAsync("/root/project"), "/root/project/src/readme.md");

        Assert.Equal(initial, afterGrant);
        Assert.Equal(initial, afterMove);
        Assert.NotEqual(initial, afterWrite);
    }

    [Fact]
    public async Task Snapshot_ShowsFilesWithoutReadRight_AsUnreadable()
    {
        using TestVault vault = await CreateTreeAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        await vault.RunAsync("grant", ("vpath", "/root/project"), ("user-public", bob.PublicKeyPath), ("rights", "list"));
        using VaultClient client = vault.Client(bob);

        VaultSnapshot snapshot = await client.GetSnapshotAsync("/root/project");

        VaultSnapshotEntry file = snapshot.Entries.Single(entry => entry.Path == "/root/project/readme.md");
        Assert.False(file.CanRead);
        Assert.False(file.CanWrite);
        Assert.True(snapshot.Entries.Single(entry => entry.Path == "/root/project/src").CanList);
    }

    [Fact]
    public async Task ExportToStream_WritesThePlaintext()
    {
        using TestVault vault = await CreateTreeAsync();
        using VaultClient client = vault.Client();
        using var destination = new MemoryStream();

        await client.ExportToStreamAsync("/root/project/src/main.cs", destination);

        Assert.Equal("class Main {}", Encoding.UTF8.GetString(destination.ToArray()));
    }

    [Fact]
    public async Task ExportToStream_NeedsTheReadRight()
    {
        using TestVault vault = await CreateTreeAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        await vault.RunAsync("grant", ("vpath", "/root/project"), ("user-public", bob.PublicKeyPath), ("rights", "list"));
        using VaultClient client = vault.Client(bob);
        using var destination = new MemoryStream();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => client.ExportToStreamAsync("/root/project/readme.md", destination));
        Assert.Equal(0, destination.Length);
    }

    [Fact]
    public async Task ExportToStream_StopsWhenCancelled()
    {
        using TestVault vault = await CreateTreeAsync();
        using VaultClient client = vault.Client();
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.ExportToStreamAsync("/root/project/readme.md",
            new MemoryStream(), new VaultExecutionOptions { CancellationToken = cancel.Token }));
    }

    [Fact]
    public async Task ExportPlan_ExpandsFoldersParentsFirst()
    {
        using TestVault vault = await CreateTreeAsync();
        await vault.ImportTextAsync("/root/top.txt", "top");
        using VaultClient client = vault.Client();
        VaultDirectoryView root = await client.BrowseDirectoryAsync("/root");

        VaultExportPlan plan = await VaultExportPlan.CreateAsync(client, root.Entries);

        Assert.Equal(["project", "project/readme.md", "project/src", "project/src/main.cs", "top.txt"],
            plan.Items.Select(item => item.RelativePath).Order(StringComparer.Ordinal));
        foreach (VaultExportItem item in plan.Items.Where(item => item.RelativePath.Contains('/')))
        {
            string parent = item.RelativePath[..item.RelativePath.LastIndexOf('/')];
            int parentIndex = plan.Items.ToList().FindIndex(other => other.RelativePath == parent);
            Assert.True(parentIndex >= 0 && parentIndex < plan.Items.ToList().IndexOf(item), item.RelativePath);
        }
        Assert.Equal(@"project\src\main.cs", plan.Items.Single(item => item.VaultPath == "/root/project/src/main.cs").WindowsPath);
        Assert.Equal(13 + 8 + 3, plan.TotalBytes);
    }

    [Fact]
    public async Task ExportPlan_LeavesOutFilesTheCallerCannotRead()
    {
        using TestVault vault = await CreateTreeAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        await vault.RunAsync("grant", ("vpath", "/root/project"), ("user-public", bob.PublicKeyPath), ("rights", "list"));
        await vault.RunAsync("grant", ("vpath", "/root/project/src/main.cs"), ("user-public", bob.PublicKeyPath), ("rights", "read"));
        using VaultClient client = vault.Client(bob);
        VaultDirectoryView project = await client.BrowseDirectoryAsync("/root/project");

        VaultExportPlan plan = await VaultExportPlan.CreateAsync(client, project.Entries);

        Assert.Equal(["src", "src/main.cs"], plan.Items.Select(item => item.RelativePath).Order(StringComparer.Ordinal));
        Assert.Equal(1, plan.SkippedUnreadable);
    }

    [Theory]
    [InlineData("report.txt", "report.txt")]
    [InlineData("a:b?.txt", "a_b_.txt")]
    [InlineData("trailing. ", "trailing")]
    [InlineData("CON", "_CON")]
    [InlineData("nul.txt", "_nul.txt")]
    [InlineData("...", "_")]
    [InlineData("tab\there", "tab_here")]
    public void SafeName_GivesWindowsValidNames(string name, string expected)
    {
        Assert.Equal(expected, VaultExportPlan.SafeName(name));
    }
}
