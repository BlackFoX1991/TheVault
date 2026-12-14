using TheVault.Api;
using TheVault.Api.Workspace;
using TheVault.Models;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// Anyone with the vault password can write node segments, so the paths in them are checked when they are
/// loaded and again where they become local paths: a crafted path must neither leave a workspace folder
/// nor make a walk of the tree run in circles.
/// </summary>
public sealed class PathTrustTests
{
    [Theory]
    [InlineData("/", true)]
    [InlineData("/root", true)]
    [InlineData("/root/a b/c.txt", true)]
    [InlineData("", false)]
    [InlineData("root", false)]
    [InlineData("/root/", false)]
    [InlineData("//root", false)]
    [InlineData("/root/../x", false)]
    [InlineData("/root/./x", false)]
    [InlineData("/root/a\\b", false)]
    public void StoredPaths_AreAbsoluteNamesWithoutDots(string path, bool expected)
    {
        Assert.Equal(expected, VaultNodeStore.IsStoredPath(path));
    }

    [Theory]
    [InlineData("/", "/", true)] // the root node lives in the root's own segment
    [InlineData("/", "/root", true)]
    [InlineData("/root", "/root/a.txt", true)]
    [InlineData("/root", "/root", false)]
    [InlineData("/root", "/", false)]
    [InlineData("/root", "/root/a/b.txt", false)]
    [InlineData("/root", "/root/..", false)]
    [InlineData("/root", "/root/.", false)]
    [InlineData("/root", "/root/a\\..\\..\\b", false)]
    [InlineData("/root", "/rootx/a.txt", false)]
    [InlineData("/root/ws", "/root/ws/../../evil.txt", false)]
    public void SegmentEntries_MustBeDirectChildrenOfTheirFolder(string dirPath, string path, bool expected)
    {
        Assert.Equal(expected, VaultNodeStore.IsChildPath(dirPath, path));
    }

    [Fact]
    public async Task Segment_ListingAnEntryOutsideItsFolder_IsRejectedOnLoad()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/ws"));
        await vault.ImportTextAsync("/root/ws/a.txt", "a");

        await VaultService.MutateStateAsInsiderAsync(vault.VaultPath, TestVault.Password,
            (_, index) => index.Nodes["/root/ws/a.txt"].Path = "/root/ws/../../evil.txt");

        InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() => vault.ReadTextAsync("/root/ws/a.txt"));
        Assert.Contains("not a direct child", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Segment_ListingItsOwnAncestor_IsRejectedOnLoad()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/a"));
        await vault.RunAsync("mkdir", ("vpath", "/root/a/b"));

        // A folder entry that points back up the tree would make every walk of it run in circles.
        await VaultService.MutateStateAsInsiderAsync(vault.VaultPath, TestVault.Password,
            (_, index) => index.Nodes["/root/a/b"].Path = "/root");

        await Assert.ThrowsAsync<InvalidDataException>(() => vault.RunAsync("verify"));
    }

    [Fact]
    public async Task WorkspacePull_DoesNotWriteOutsideTheWorkspaceFolder()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/ws"));
        await vault.ImportTextAsync("/root/ws/readme.md", "# readme");
        using VaultClient client = vault.Client();
        VaultOverview overview = await client.GetOverviewAsync();
        string local = Path.Combine(vault.Root, "nested", "workspace");
        (VaultWorkspace workspace, WorkspaceSyncReport _) = await VaultWorkspace.CreateAsync(client, new WorkspaceOptions
        {
            VaultId = overview.VaultId,
            ActorId = (await client.GetSessionInfoAsync()).ActorId,
            VaultLocation = vault.VaultPath,
            VaultFolder = "/root/ws",
            LocalPath = local,
            StatePath = Path.Combine(vault.Root, "workspace.state.json")
        });

        await vault.ImportTextAsync("/root/ws/payload.txt", "payload");
        await VaultService.MutateStateAsInsiderAsync(vault.VaultPath, TestVault.Password,
            (_, index) => index.Nodes["/root/ws/payload.txt"].Path = "/root/ws/../../escaped.txt");

        await Assert.ThrowsAsync<InvalidDataException>(() => workspace.SyncAsync(client, approveDeletions: true));
        Assert.False(File.Exists(Path.Combine(vault.Root, "escaped.txt")));
        Assert.False(File.Exists(Path.Combine(vault.Root, "nested", "escaped.txt")));
    }

    [Fact]
    public async Task WorkspaceLocalPaths_StayInsideTheWorkspaceFolder()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/ws"));
        using VaultClient client = vault.Client();
        VaultOverview overview = await client.GetOverviewAsync();
        string local = Path.Combine(vault.Root, "workspace");
        (VaultWorkspace workspace, WorkspaceSyncReport _) = await VaultWorkspace.CreateAsync(client, new WorkspaceOptions
        {
            VaultId = overview.VaultId,
            ActorId = (await client.GetSessionInfoAsync()).ActorId,
            VaultLocation = vault.VaultPath,
            VaultFolder = "/root/ws",
            LocalPath = local,
            StatePath = Path.Combine(vault.Root, "workspace.state.json")
        });

        Assert.Equal(Path.Combine(local, "src", "main.cs"), workspace.ToLocalPath("src/main.cs"));
        Assert.Throws<InvalidDataException>(() => workspace.ToLocalPath("../outside.txt"));
        Assert.Throws<InvalidDataException>(() => workspace.ToLocalPath("src/../../outside.txt"));
        Assert.Throws<InvalidDataException>(() => workspace.ToLocalPath(Path.Combine(vault.Root, "outside.txt")));
        Assert.Throws<InvalidDataException>(() => workspace.ToLocalPath("../workspace-sibling/x.txt"));
    }

    [Fact]
    public async Task TrashRestore_RefusesARecordWithAPathOutsideTheDeletedEntry()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/docs"));
        await vault.ImportTextAsync("/root/docs/a.txt", "a");
        await vault.RunAsync("delete", ("vpath", "/root/docs"));
        using VaultClient client = vault.Client();
        VaultTrashEntry entry = Assert.Single(await client.GetTrashAsync());

        await VaultService.MutateStateAsInsiderAsync(vault.VaultPath, TestVault.Password, (_, index) =>
        {
            TrashItem item = index.TrashItems.Get(entry.Id)!;
            item.Nodes.Single(node => node.Path == "/root/docs/a.txt").Path = "/root/docs/../../x.txt";
            index.TrashItems.Set(item);
        });

        InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() => client.RestoreFromTrashAsync(entry.Id));
        Assert.Contains("trash record is damaged", error.Message, StringComparison.Ordinal);
        Assert.Single(await client.GetTrashAsync());
    }

    [Fact]
    public async Task StateManifest_WithASegmentNameThatIsNotAHash_IsRefused()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.ImportTextAsync("/root/a.txt", "alpha");

        // Manifest names become file names; a member must not be able to point one outside the folder.
        VaultMetadata metadata = vault.ReadDecryptedMetadata();
        string digest = metadata.StateDigests.First(entry => entry.Key != "index" && !entry.Key.Contains(':')).Value;
        metadata.StateDigests["..\\..\\outside"] = digest;
        byte[] vaultKey = TheVault.Security.CryptoService.DeriveKey(TestVault.Password, metadata.Kdf);
        await VaultService.SaveMetadataAsync(vault.VaultPath, metadata, vaultKey, CancellationToken.None);

        InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() => vault.ReadTextAsync("/root/a.txt"));
        Assert.Contains("invalid node segment", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FolderImport_SkipsLinksInsideTheFolder()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        string source = Path.Combine(vault.Root, "src");
        string outside = Path.Combine(vault.Root, "outside");
        Directory.CreateDirectory(Path.Combine(source, "sub"));
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(source, "sub", "a.txt"), "a");
        File.WriteAllText(Path.Combine(outside, "secret.txt"), "secret");
        CreateDirectoryLink(Path.Combine(source, "sub", "loop"), source); // back up into the folder
        CreateDirectoryLink(Path.Combine(source, "elsewhere"), outside);  // out of it

        List<string> output = await vault.RunAsync("import", ("src", source), ("vpath", "/root"));

        using VaultClient client = vault.Client();
        List<string> paths = (await client.GetSnapshotAsync("/root")).Entries.Select(entry => entry.Path).ToList();
        Assert.Contains(paths, path => path.EndsWith("/sub/a.txt", StringComparison.Ordinal));
        Assert.DoesNotContain(paths, path => path.Contains("loop", StringComparison.Ordinal)
            || path.Contains("elsewhere", StringComparison.Ordinal) || path.EndsWith("secret.txt", StringComparison.Ordinal));
        Assert.Equal(2, output.Count(line => line.Contains("links are not imported", StringComparison.Ordinal)));
    }

    private static void CreateDirectoryLink(string link, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, target);
            return;
        }

        // A junction needs no special right, unlike a symbolic link.
        var start = new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true
        };
        using System.Diagnostics.Process mklink = System.Diagnostics.Process.Start(start)!;
        mklink.StandardOutput.ReadToEnd();
        mklink.WaitForExit();
        Assert.Equal(0, mklink.ExitCode);
    }
}
