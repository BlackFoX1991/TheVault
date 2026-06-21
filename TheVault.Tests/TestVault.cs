using TheVault.Cli;
using TheVault.Services;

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
            ["pass"] = Password,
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

    public async Task<List<string>> RunAsync(string command, params (string Key, string Value)[] options)
    {
        List<string> output = new();
        using (VaultOutput.Redirect(output.Add))
        {
            CommandLine cli = Cli(command, options);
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
                default:
                    throw new ArgumentOutOfRangeException(nameof(command), command, "Unhandled test command.");
            }
        }

        return output;
    }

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
