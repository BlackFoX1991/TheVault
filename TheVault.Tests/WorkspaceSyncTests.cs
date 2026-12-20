using TheVault.Api;
using TheVault.Api.Workspace;
using TheVault.Models;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// A workspace mirrors a vault folder into a real folder and syncs both ways. Each test changes one side
/// (or both) and checks the other after a round.
/// </summary>
public sealed class WorkspaceSyncTests
{
    private sealed class Fixture : IDisposable
    {
        public required TestVault Vault { get; init; }
        public required VaultClient Client { get; init; }
        public required VaultWorkspace Workspace { get; set; }
        public required WorkspaceSyncReport Created { get; init; }
        public string Local => Workspace.State.LocalPath;

        public string File(string relative) => Path.Combine(Local, relative.Replace('/', Path.DirectorySeparatorChar));
        public string Read(string relative) => System.IO.File.ReadAllText(File(relative));
        public void Write(string relative, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File(relative))!);
            System.IO.File.WriteAllText(File(relative), text);
        }
        public Task<WorkspaceSyncReport> SyncAsync(bool approve = false) => Workspace.SyncAsync(Client, approve);
        public Task<string> VaultText(string vpath) => Vault.ReadTextAsync(vpath);
        /// <summary>Checked as the owner, who sees everything.</summary>
        public async Task<bool> InVault(string vpath)
        {
            using VaultClient owner = Vault.Client();
            return (await owner.GetSnapshotAsync("/root")).Entries.Any(entry => entry.Path == vpath);
        }

        public void Dispose()
        {
            Client.Dispose();
            Vault.Dispose();
        }
    }

    private static async Task<Fixture> CreateAsync(Func<TestVault, Task>? arrange = null, TestVault.UserKey? asUser = null,
        Func<TestVault, Task<TestVault.UserKey>>? user = null)
    {
        TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/ws"));
        await vault.RunAsync("mkdir", ("vpath", "/root/ws/src"));
        await vault.ImportTextAsync("/root/ws/readme.md", "# readme");
        await vault.ImportTextAsync("/root/ws/src/main.cs", "class Main {}");
        if (arrange is not null)
            await arrange(vault);
        TestVault.UserKey? key = user is null ? asUser : await user(vault);
        VaultClient client = vault.Client(key);
        VaultOverview overview = await client.GetOverviewAsync();
        (VaultWorkspace workspace, WorkspaceSyncReport report) = await VaultWorkspace.CreateAsync(client, new WorkspaceOptions
        {
            VaultId = overview.VaultId,
            ActorId = (await client.GetSessionInfoAsync()).ActorId,
            VaultLocation = vault.VaultPath,
            VaultFolder = "/root/ws",
            LocalPath = Path.Combine(vault.Root, "workspace"),
            StatePath = Path.Combine(vault.Root, "workspace.state.json")
        });
        return new Fixture { Vault = vault, Client = client, Workspace = workspace, Created = report };
    }

    [Fact]
    public async Task Create_FillsTheFolderFromTheVault()
    {
        using Fixture f = await CreateAsync(async vault =>
        {
            await vault.RunAsync("mkdir", ("vpath", "/root/ws/bin"));
            await vault.ImportTextAsync("/root/ws/bin/out.dll", "binary");
        });

        Assert.Equal("# readme", f.Read("readme.md"));
        Assert.Equal("class Main {}", f.Read("src/main.cs"));
        Assert.False(Directory.Exists(f.File("bin")), "ignored folders are not filled");
        Assert.Equal(2, f.Created.Downloaded);
        Assert.True(File.Exists(f.Workspace.StatePath));
        Assert.False(f.Workspace.StatePath.StartsWith(f.Local + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase),
            "the state lives outside the working folder");
        WorkspaceSyncReport again = await f.SyncAsync();
        Assert.False(again.HasChanges, Describe(again));
    }

    [Fact]
    public async Task Create_RefusesANonEmptyFolder()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        using VaultClient client = vault.Client();
        string local = Path.Combine(vault.Root, "busy");
        Directory.CreateDirectory(local);
        File.WriteAllText(Path.Combine(local, "x.txt"), "x");

        await Assert.ThrowsAsync<IOException>(() => VaultWorkspace.CreateAsync(client, new WorkspaceOptions
        {
            VaultId = "v", ActorId = "a", VaultLocation = vault.VaultPath, VaultFolder = "/root", LocalPath = local,
            StatePath = Path.Combine(vault.Root, "busy.json")
        }));
    }

    [Fact]
    public async Task LocalEdit_IsWrittenToTheVault()
    {
        using Fixture f = await CreateAsync();
        f.Write("src/main.cs", "class Main { int x; }");

        WorkspaceSyncReport report = await f.SyncAsync();

        Assert.Equal(1, report.Uploaded);
        Assert.Equal("class Main { int x; }", await f.VaultText("/root/ws/src/main.cs"));
        Assert.False((await f.SyncAsync()).HasChanges);
    }

    [Fact]
    public async Task LocalNewFolderAndFile_AreCreatedInTheVault()
    {
        using Fixture f = await CreateAsync();
        f.Write("docs/api/notes.md", "notes");
        Directory.CreateDirectory(f.File("empty"));

        WorkspaceSyncReport report = await f.SyncAsync();

        Assert.Equal("notes", await f.VaultText("/root/ws/docs/api/notes.md"));
        Assert.True(await f.InVault("/root/ws/empty"));
        Assert.Equal(3, report.FoldersCreated);
        Assert.Empty(report.Failed);
    }

    [Fact]
    public async Task LocalDelete_DeletesInTheVault()
    {
        using Fixture f = await CreateAsync();
        File.Delete(f.File("readme.md"));
        Directory.Delete(f.File("src"), recursive: true);

        WorkspaceSyncReport report = await f.SyncAsync();

        Assert.False(await f.InVault("/root/ws/readme.md"));
        Assert.False(await f.InVault("/root/ws/src/main.cs"));
        Assert.False(await f.InVault("/root/ws/src"));
        Assert.Equal(2, report.DeletedInVault);
    }

    [Fact]
    public async Task LocalRename_IsAMove_AndKeepsDirectGrants()
    {
        TestVault.UserKey? bob = null;
        using Fixture f = await CreateAsync(async vault =>
        {
            bob = await vault.CreateUserKeyAsync("bob");
            await vault.RunAsync("grant", ("vpath", "/root/ws/readme.md"), ("user-public", bob.PublicKeyPath), ("rights", "read"));
        });
        File.Move(f.File("readme.md"), f.File("src/README.md"));

        WorkspaceSyncReport report = await f.SyncAsync();

        Assert.Equal(1, report.Moved);
        Assert.Equal(0, report.Uploaded);
        Assert.False(await f.InVault("/root/ws/readme.md"));
        Assert.Equal("# readme", await f.Vault.ReadTextAsAsync(bob!, "/root/ws/src/README.md"));
    }

    [Fact]
    public async Task VaultChanges_ReachTheFolder()
    {
        using Fixture f = await CreateAsync();
        await f.Vault.WriteTextAsync("/root/ws/readme.md", "# changed in the vault");
        await f.Vault.ImportTextAsync("/root/ws/src/new.cs", "class New {}");
        await f.Vault.RunAsync("delete", ("vpath", "/root/ws/src/main.cs"));

        WorkspaceSyncReport report = await f.SyncAsync();

        Assert.Equal("# changed in the vault", f.Read("readme.md"));
        Assert.Equal("class New {}", f.Read("src/new.cs"));
        Assert.False(File.Exists(f.File("src/main.cs")));
        Assert.Equal(2, report.Downloaded);
        Assert.Equal(1, report.DeletedLocally);
    }

    [Fact]
    public async Task BothChanged_KeepsBothVersions()
    {
        using Fixture f = await CreateAsync();
        await f.Vault.WriteTextAsync("/root/ws/readme.md", "vault version");
        f.Write("readme.md", "local version");

        WorkspaceSyncReport report = await f.SyncAsync();

        (string path, string copy) = Assert.Single(report.Conflicts);
        Assert.Equal("readme.md", path);
        Assert.Equal("vault version", f.Read("readme.md"));
        Assert.Equal("local version", f.Read(copy));
        Assert.Equal("vault version", await f.VaultText("/root/ws/readme.md"));
        Assert.Equal("local version", await f.VaultText("/root/ws/" + copy));
        Assert.False((await f.SyncAsync()).HasChanges);
    }

    [Fact]
    public async Task DeletedInVault_ButChangedHere_IsCreatedAgain()
    {
        using Fixture f = await CreateAsync();
        await f.Vault.RunAsync("delete", ("vpath", "/root/ws/readme.md"));
        f.Write("readme.md", "kept");

        WorkspaceSyncReport report = await f.SyncAsync();

        Assert.Equal("kept", await f.VaultText("/root/ws/readme.md"));
        Assert.Contains(report.Warnings, warning => warning.StartsWith("readme.md", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ReadOnlyFiles_StayReadOnly_AndEditsAreRefused()
    {
        using Fixture f = await CreateAsync(user: async vault =>
        {
            TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
            await vault.RunAsync("grant", ("vpath", "/root/ws"), ("user-public", bob.PublicKeyPath), ("rights", "read,list"));
            return bob;
        });
        Assert.True(File.GetAttributes(f.File("readme.md")).HasFlag(FileAttributes.ReadOnly));

        File.SetAttributes(f.File("readme.md"), FileAttributes.Normal);
        f.Write("readme.md", "bob was here");
        WorkspaceSyncReport report = await f.SyncAsync();

        Assert.Contains(report.Denied, denied => denied.Path == "readme.md");
        Assert.Equal("# readme", await f.VaultText("/root/ws/readme.md"));
    }

    [Fact]
    public async Task UnreadableFiles_StayOut_AndAreNeverDeleted()
    {
        using Fixture f = await CreateAsync(user: async vault =>
        {
            TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
            await vault.RunAsync("grant", ("vpath", "/root/ws"), ("user-public", bob.PublicKeyPath), ("rights", "list,create"));
            await vault.RunAsync("grant", ("vpath", "/root/ws/readme.md"), ("user-public", bob.PublicKeyPath), ("rights", "read"));
            return bob;
        });

        Assert.True(File.Exists(f.File("readme.md")));
        Assert.False(File.Exists(f.File("src/main.cs")));
        WorkspaceSyncReport report = await f.SyncAsync();

        Assert.True(await f.InVault("/root/ws/src/main.cs"));
        Assert.Equal(0, report.DeletedInVault);
    }

    [Fact]
    public async Task ManyLocalDeletions_WaitForApproval()
    {
        using Fixture f = await CreateAsync(async vault =>
        {
            await vault.RunAsync("mkdir", ("vpath", "/root/ws/many"));
            for (int i = 0; i < 30; i++)
                await vault.ImportTextAsync($"/root/ws/many/f{i}.txt", "x" + i);
        });
        Directory.Delete(f.File("many"), recursive: true);

        WorkspaceSyncReport held = await f.SyncAsync();
        Assert.True(held.DeletionApprovalNeeded);
        Assert.Equal(30, held.PendingDeletions.Count);
        Assert.True(await f.InVault("/root/ws/many/f7.txt"));

        WorkspaceSyncReport restored = await f.Workspace.RestorePendingDeletionsAsync(f.Client);
        Assert.Equal(30, restored.Downloaded);
        Assert.Equal("x7", f.Read("many/f7.txt"));

        Directory.Delete(f.File("many"), recursive: true);
        WorkspaceSyncReport approved = await f.SyncAsync(approve: true);
        Assert.Equal(30, approved.DeletedInVault);
        Assert.False(await f.InVault("/root/ws/many"));
    }

    [Fact]
    public async Task IgnoredFiles_AreNotSent()
    {
        using Fixture f = await CreateAsync();
        f.Write("bin/Debug/app.dll", "build output");
        f.Write("scratch.tmp", "temp");
        f.Write(".vs/settings.json", "{}");

        WorkspaceSyncReport report = await f.SyncAsync();

        Assert.False(report.HasChanges);
        Assert.False(await f.InVault("/root/ws/bin"));
        Assert.False(await f.InVault("/root/ws/scratch.tmp"));
    }

    [Fact]
    public async Task LostBaseline_IsRebuiltWithoutConflicts()
    {
        using Fixture f = await CreateAsync();
        // A crash right after the files were written, before the state was saved: the folder is full, the
        // baseline is empty.
        f.Workspace.State.Entries.Clear();
        f.Workspace.State.Save(f.Workspace.StatePath);
        VaultWorkspace reloaded = VaultWorkspace.Load(f.Workspace.StatePath);
        f.Workspace = reloaded;

        WorkspaceSyncReport report = await reloaded.SyncAsync(f.Client);

        Assert.Empty(report.Conflicts);
        Assert.Equal(0, report.Uploaded);
        Assert.Equal(0, report.Downloaded);
        Assert.Contains("src/main.cs", (IDictionary<string, WorkspaceEntry>)reloaded.State.Entries);
    }

    [Fact]
    public async Task MissingWorkspaceFolder_IsNotReadAsDeletions()
    {
        using Fixture f = await CreateAsync();
        Directory.Delete(f.Local, recursive: true);

        WorkspaceSyncReport report = await f.SyncAsync();

        Assert.NotEmpty(report.Warnings);
        Assert.True(await f.InVault("/root/ws/readme.md"));
    }

    private static string Describe(WorkspaceSyncReport r) =>
        $"up {r.Uploaded} down {r.Downloaded} moved {r.Moved} delVault {r.DeletedInVault} delLocal {r.DeletedLocally} folders {r.FoldersCreated} " +
        $"conflicts [{string.Join(", ", r.Conflicts)}] failed [{string.Join(", ", r.Failed)}] warnings [{string.Join(" | ", r.Warnings)}]";

    [Theory]
    [InlineData("bin", true, true)]
    [InlineData("bin", false, false)]
    [InlineData("Program.tmp", false, true)]
    [InlineData("~$report.docx", false, true)]
    [InlineData("node_modules", true, true)]
    [InlineData("main.cs", false, false)]
    public void Ignore_MatchesNamesAtAnyDepth(string name, bool isDirectory, bool ignored)
    {
        Assert.Equal(ignored, new WorkspaceIgnore(WorkspaceIgnore.Defaults).IsIgnored(name, isDirectory));
    }

    /// <summary>Forwards every call to a client and runs a callback before each export batch.</summary>
    public class ExportHookProxy : System.Reflection.DispatchProxy
    {
        public IVaultClient Inner { get; set; } = null!;
        public Action BeforeExport { get; set; } = () => { };
        public List<string> Destinations { get; } = [];

        protected override object? Invoke(System.Reflection.MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod!.Name is nameof(IVaultClient.ExportManyAsync) or nameof(IVaultClient.ExportFileAsync))
            {
                if (args![0] is IEnumerable<VaultExportRequest> requests)
                    Destinations.AddRange(requests.Select(request => request.OutputPath));
                else if (args[1] is string destination)
                    Destinations.Add(destination);
                BeforeExport();
            }
            try
            {
                return targetMethod.Invoke(Inner, args);
            }
            catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is not null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                throw;
            }
        }
    }

    [Fact]
    public async Task Pull_KeepsALocalEditSavedWhileTheDownloadRan()
    {
        using Fixture f = await CreateAsync();
        await f.Vault.WriteTextAsync("/root/ws/readme.md", "# changed in the vault");
        IVaultClient client = System.Reflection.DispatchProxy.Create<IVaultClient, ExportHookProxy>();
        var proxy = (ExportHookProxy)client;
        proxy.Inner = f.Client;
        bool edited = false;
        proxy.BeforeExport = () =>
        {
            if (edited)
                return;
            edited = true;
            f.Write("readme.md", "# edited locally while downloading");
        };

        WorkspaceSyncReport report = await f.Workspace.SyncAsync(client);

        Assert.Equal("# edited locally while downloading", f.Read("readme.md"));
        Assert.Contains(report.Failed, failure => failure.Path == "readme.md" && failure.Message.Contains("Changed locally", StringComparison.Ordinal));
        Assert.Empty(Directory.GetFileSystemEntries(f.Local, "*.tmp-*", SearchOption.AllDirectories));

        // The next round sees both changes and keeps both.
        WorkspaceSyncReport next = await f.SyncAsync();
        (string original, string copy) = Assert.Single(next.Conflicts);
        Assert.Equal("readme.md", original);
        Assert.Equal("# changed in the vault", f.Read("readme.md"));
        Assert.Equal("# edited locally while downloading", f.Read(copy));
    }

    [Fact]
    public async Task Pull_StagesDownloadsUnderShortPathsAtTheWorkspaceRoot()
    {
        using Fixture f = await CreateAsync(async vault =>
        {
            await vault.RunAsync("mkdir", ("vpath", "/root/ws/a-rather-long-folder-name"));
            await vault.RunAsync("mkdir", ("vpath", "/root/ws/a-rather-long-folder-name/and-another-long-one"));
        });
        const string deep = "/root/ws/a-rather-long-folder-name/and-another-long-one/a-long-file-name-for-the-test.txt";
        await f.Vault.ImportTextAsync(deep, "deep");
        IVaultClient client = System.Reflection.DispatchProxy.Create<IVaultClient, ExportHookProxy>();
        var proxy = (ExportHookProxy)client;
        proxy.Inner = f.Client;

        await f.Workspace.SyncAsync(client);

        string staged = Assert.Single(proxy.Destinations);
        string target = f.File(deep["/root/ws/".Length..]);
        Assert.Equal(Path.Combine(f.Local, ".thevault.tmp-pull"), Path.GetDirectoryName(staged));
        Assert.True(staged.Length < target.Length, $"{staged} is not shorter than {target}");
        Assert.Equal("deep", f.Read(deep["/root/ws/".Length..]));
        Assert.Empty(Directory.GetFileSystemEntries(f.Local, "*.tmp-*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task UnverifiedContent_IsNotPulled_AndTheRestSyncs()
    {
        using Fixture f = await CreateAsync();
        await f.Vault.WriteTextAsync("/root/ws/readme.md", "# changed");
        await f.Vault.WriteTextAsync("/root/ws/src/main.cs", "class Changed {}");
        // Someone strips the writer's signature from one file: it is not handed out.
        await TheVault.Services.VaultService.MutateStateAsInsiderAsync(f.Vault.VaultPath, TestVault.Password,
            (_, index) => index.Nodes["/root/ws/src/main.cs"].ContentSignature = null);

        WorkspaceSyncReport report = await f.SyncAsync();

        Assert.Equal("# changed", f.Read("readme.md"));
        Assert.Equal("class Main {}", f.Read("src/main.cs"));
        Assert.Contains(report.Failed, failed => failed.Path == "src/main.cs");
    }
}
