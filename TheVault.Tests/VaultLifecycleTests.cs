using TheVault.Cli;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

public sealed class VaultLifecycleTests
{
    [Fact]
    public async Task Init_CreatesVaultArtifacts()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();

        Assert.True(File.Exists(Path.Combine(vault.VaultPath, "vault.json")));
        Assert.True(File.Exists(Path.Combine(vault.VaultPath, "index.enc")));
        Assert.True(File.Exists(vault.KeyPath));
    }

    [Fact]
    public async Task WriteThenRead_RoundtripsContent()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();

        await vault.WriteTextAsync("/root/hello.txt", "Hallo Welt");
        string read = await vault.ReadTextAsync("/root/hello.txt");

        Assert.Equal("Hallo Welt", read);
    }

    [Fact]
    public async Task Verify_OnHealthyVault_ReportsIntegrityOk()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.WriteTextAsync("/root/a.txt", "one");
        await vault.WriteTextAsync("/root/b.txt", "two");

        List<string> output = await vault.RunAsync("verify");

        Assert.Contains(output, line => line.Contains("State integrity OK", StringComparison.Ordinal));
        Assert.Contains(output, line => line.Contains("Journal integrity OK", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Read_WithWrongPassword_Throws()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.WriteTextAsync("/root/secret.txt", "classified");

        CommandLine cli = CommandLine.From("cat", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["path"] = vault.VaultPath,
            ["pass"] = "the wrong password",
            ["vpath"] = "/root/secret.txt",
        });

        VaultService service = new();
        await Assert.ThrowsAsync<InvalidDataException>(() => service.ReadFileBytesAsync(cli));
    }
}
