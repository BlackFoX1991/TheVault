using TheVault.Cli;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// Helpers for driving <see cref="VaultService"/> through its public command surface against a
/// throwaway vault directory. Test vaults use a deliberately weak Argon2 cost (stored in the vault
/// metadata, so it is reused on every open) to keep the suite fast.
/// </summary>
internal sealed class TestVault : IDisposable
{
    public const string Password = "correct horse battery staple";

    private TestVault(string root)
    {
        Root = root;
        VaultPath = Path.Combine(root, "vault");
    }

    public string Root { get; }

    public string VaultPath { get; }

    public string KeyPath => Path.Combine(VaultPath, "keys", "owner.key.json");

    /// <summary>The vault password (and, by default, the owner key password).</summary>
    public string VaultPassword { get; private init; } = Password;

    /// <summary>Password of the v0.8 fixture vault (see Fixtures/v0.8/README.md).</summary>
    public const string FixturePassword = "fixture vault password";

    /// <summary>
    /// Copies the vault fixture <paramref name="name"/> (a folder under Fixtures/ with <c>vault/</c> and
    /// <c>users/</c>) into a throwaway folder and returns a helper for it.
    /// </summary>
    public static TestVault CreateFromFixture(string name, string vaultPassword = FixturePassword)
    {
        string source = Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
        string root = Path.Combine(Path.GetTempPath(), "thevault-tests", Guid.NewGuid().ToString("N"));
        CopyDirectory(source, root);
        return new TestVault(root) { VaultPassword = vaultPassword };
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
        }

        foreach (string directory in Directory.GetDirectories(source))
        {
            CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }
    }

    /// <summary>The second user of the v0.8 fixture.</summary>
    public UserKey FixtureBob => new("bob", Path.Combine(Root, "users", "bob.key.json"), Path.Combine(Root, "users", "bob.key.pub.pem"), "bob key password");

    /// <summary>The plaintext (bootstrap) part of vault.json: version, index file name, KDF.</summary>
    public TheVault.Models.VaultMetadata ReadMetadata()
    {
        return System.Text.Json.JsonSerializer.Deserialize<TheVault.Models.VaultMetadata>(
            File.ReadAllText(Path.Combine(VaultPath, "vault.json")), TheVault.Serialization.JsonOptions.Pretty)!;
    }

    /// <summary>Full path of the index file the committed metadata names.</summary>
    public string IndexPath => Path.Combine(VaultPath, ReadMetadata().IndexFile);

    /// <summary>The metadata with its confidential part decrypted (manifest, journal file, ...), using the
    /// vault password <paramref name="password"/> (default: this vault's).</summary>
    public TheVault.Models.VaultMetadata ReadDecryptedMetadata(string? password = null)
    {
        TheVault.Models.VaultMetadata metadata = ReadMetadata();
        byte[] vaultKey = TheVault.Security.CryptoService.DeriveKey(password ?? VaultPassword, metadata.Kdf);
        VaultService.DecryptConfidentialMetadata(metadata, vaultKey);
        return metadata;
    }

    /// <summary>The committed segment file of <paramref name="dirPath"/> (layout 2; the file the previous
    /// commit used may still be there until the next commit collects it).</summary>
    public string SegmentPathOf(string dirPath)
    {
        string hash = SegmentHashOf(dirPath);
        string digest = ReadDecryptedMetadata().StateDigests[hash];
        string path = Path.Combine(VaultPath, "segments", VaultNodeStore.ShadowSegmentFileName(hash, digest));
        Assert.True(File.Exists(path), path);
        return path;
    }

    /// <summary>
    /// The object files the committed state still uses: those in the objects folder minus the ones the last
    /// commit stopped using (they are deleted by the next commit, see <c>PendingObjectDeletes</c>).
    /// </summary>
    public string[] LiveObjectFiles(string? password = null)
    {
        var pending = new HashSet<string>(ReadDecryptedMetadata(password).PendingObjectDeletes ?? [], StringComparer.Ordinal);
        return Directory.GetFiles(Path.Combine(VaultPath, "objects")).Where(file => !pending.Contains(Path.GetFileName(file))).ToArray();
    }

    /// <summary>The state files the committed metadata names, relative to the vault folder ('/' separated).</summary>
    public HashSet<string> CommittedStateFiles(string? password = null) => VaultService.CommittedStateFiles(VaultPath, ReadDecryptedMetadata(password));

    /// <summary>
    /// Asserts that the vault folder holds no state file beyond those of the committed state and of
    /// <paramref name="previous"/> (the state before the last commit, kept by it for one more commit), and no
    /// leftover of an interrupted write.
    /// </summary>
    public void AssertOnlyStateFilesOf(IReadOnlySet<string> previous, string? password = null)
    {
        HashSet<string> allowed = CommittedStateFiles(password);
        allowed.UnionWith(previous);
        Assert.All(StateFilesOnDisk(), file => Assert.Contains(file, allowed));
    }

    /// <summary>Every state file (and state temp file) in the vault folder, relative and '/' separated.</summary>
    public List<string> StateFilesOnDisk()
    {
        var onDisk = new List<string>();
        foreach (string folder in new[] { "segments", "journal", VaultService.HistoryFolder, VaultService.TrashFolder })
        {
            string directory = Path.Combine(VaultPath, folder);
            if (Directory.Exists(directory))
                onDisk.AddRange(Directory.GetFiles(directory).Select(file => folder + "/" + Path.GetFileName(file)));
        }
        onDisk.AddRange(Directory.GetFiles(VaultPath, "index*").Select(Path.GetFileName)!);
        onDisk.AddRange(Directory.GetFiles(VaultPath, "vault.json.tmp-*").Select(Path.GetFileName)!);
        return onDisk;
    }

    /// <summary>The segment hash of <paramref name="dirPath"/> as this vault names it: keyed from format 13/14
    /// on (derived from the vault password), the plain SHA-256 before.</summary>
    public string SegmentHashOf(string dirPath)
    {
        TheVault.Models.VaultMetadata metadata = ReadMetadata();
        if (!TheVault.Models.VaultMetadata.IsKeyedSegmentsVersion(metadata.Version))
        {
            return VaultNodeStore.HashDir(dirPath);
        }

        byte[] vaultKey = TheVault.Security.CryptoService.DeriveKey(VaultPassword, metadata.Kdf);
        return VaultNodeStore.SegmentName(dirPath, VaultService.DeriveSegmentNameKey(vaultKey, metadata.VaultId));
    }

    public static TestVault CreateEmpty()
    {
        string root = Path.Combine(Path.GetTempPath(), "thevault-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return new TestVault(root);
    }

    /// <summary>Creates an initialized vault (compression on by default) and returns the helper.</summary>
    public static async Task<TestVault> CreateInitializedAsync(bool compress = true)
    {
        TestVault vault = CreateEmpty();
        await vault.RunAsync("init", ("compress", compress ? "true" : "false"));
        return vault;
    }

    public CommandLine Cli(string command, params (string Key, string Value)[] options)
    {
        Dictionary<string, string> map = new(StringComparer.OrdinalIgnoreCase)
        {
            ["path"] = VaultPath,
            ["pass"] = VaultPassword,
            // Weak KDF so test vaults derive keys quickly; persisted in metadata and reused on open.
            ["argon-memory"] = "8",
            ["argon-iterations"] = "1",
            ["argon-parallelism"] = "1",
        };
        foreach ((string key, string value) in options)
        {
            map[key] = value;
        }

        return CommandLine.From(command, map);
    }

    public Task<List<string>> RunAsync(string command, params (string Key, string Value)[] options) =>
        ExecuteAsync(Cli(command, options));

    /// <summary>Runs a command as <paramref name="user"/> (vault password + that user's key).</summary>
    public Task<List<string>> RunAsAsync(UserKey user, string command, params (string Key, string Value)[] options) =>
        ExecuteAsync(CliAs(user, command, options));

    private static async Task<List<string>> ExecuteAsync(CommandLine cli)
    {
        string command = cli.Command!;
        List<string> output = new();
        using (VaultOutput.Redirect(output.Add))
        {
            VaultService service = new();
            switch (command)
            {
                case "init":
                    await service.InitAsync(cli);
                    break;
                case "mkdir":
                    await service.MakeDirectoryAsync(cli);
                    break;
                case "write":
                    await service.WriteFileAsync(cli);
                    break;
                case "delete":
                    await service.DeleteAsync(cli);
                    break;
                case "verify":
                    await service.VerifyAsync(cli);
                    break;
                case "change-password":
                    await service.ChangeVaultPasswordAsync(cli);
                    break;
                case "import":
                    await service.ImportFileAsync(cli);
                    break;
                case "move":
                    await service.MoveAsync(cli);
                    break;
                case "copy":
                    await service.CopyAsync(cli);
                    break;
                case "grant":
                    await service.GrantAsync(cli);
                    break;
                case "revoke":
                    await service.RevokeAsync(cli);
                    break;
                case "ls":
                    await service.ListAsync(cli);
                    break;
                case "tree":
                    await service.TreeAsync(cli);
                    break;
                case "users":
                    await service.UsersAsync(cli);
                    break;
                case "info":
                    await service.InfoAsync(cli);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(command), command, "Unhandled test command.");
            }
        }

        return output;
    }

    /// <summary>A second user's encrypted key pair, created outside the vault folder.</summary>
    public sealed record UserKey(string Name, string KeyPath, string PublicKeyPath, string Password);

    /// <summary>Creates an encrypted key pair for another user (its own key password) next to the vault.</summary>
    public async Task<UserKey> CreateUserKeyAsync(string name)
    {
        string keyPath = Path.Combine(Root, "users", name + ".key.json");
        string password = name + " key password";
        CommandLine cli = CommandLine.From("keygen", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["key"] = keyPath,
            ["key-pass"] = password,
        });
        using (VaultOutput.Redirect(_ => { }))
        {
            await new VaultService().KeyGenAsync(cli);
        }

        return new UserKey(name, keyPath, TheVault.Security.CryptoService.GetPublicKeySidecarPath(keyPath), password);
    }

    /// <summary>An API client on this vault, as the owner or as <paramref name="user"/>.</summary>
    public TheVault.Api.VaultClient Client(UserKey? user = null) =>
        new(new TheVault.Api.VaultConnectionOptions(VaultPath, VaultPassword, user?.KeyPath ?? KeyPath, user?.Password ?? VaultPassword));

    /// <summary>Command line that opens the vault as <paramref name="user"/> (vault password + that user's key).</summary>
    public CommandLine CliAs(UserKey user, string command, params (string Key, string Value)[] options)
    {
        CommandLine cli = Cli(command, options);
        cli.Options["key"] = user.KeyPath;
        cli.Options["key-pass"] = user.Password;
        return cli;
    }

    /// <summary>Reads a file as <paramref name="user"/>.</summary>
    public async Task<string> ReadTextAsAsync(UserKey user, string vpath)
    {
        byte[] bytes = await new VaultService().ReadFileBytesAsync(CliAs(user, "cat", ("vpath", vpath)));
        return System.Text.Encoding.UTF8.GetString(bytes);
    }

    /// <summary>Imports <paramref name="text"/> as a file at <paramref name="vpath"/> (via a temp source file).</summary>
    public async Task ImportTextAsync(string vpath, string text)
    {
        string source = Path.Combine(Root, "src-" + Guid.NewGuid().ToString("N"), VfsNameOf(vpath));
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        await File.WriteAllTextAsync(source, text);
        await RunAsync("import", ("src", source), ("vpath", vpath));
    }

    private static string VfsNameOf(string vpath) => vpath[(vpath.LastIndexOf('/') + 1)..];

    public async Task WriteTextAsync(string vpath, string text)
    {
        await RunAsync("write", ("vpath", vpath), ("text", text));
    }

    public async Task<TheVault.Models.VaultOverview> GetOverviewAsync()
    {
        return await new VaultService().GetOverviewAsync(Cli("overview"));
    }

    public async Task<string> ReadTextAsync(string vpath)
    {
        VaultService service = new();
        byte[] bytes = await service.ReadFileBytesAsync(Cli("cat", ("vpath", vpath)));
        return System.Text.Encoding.UTF8.GetString(bytes);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Root))
            {
                Directory.Delete(Root, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup of the throwaway directory.
        }
    }
}
