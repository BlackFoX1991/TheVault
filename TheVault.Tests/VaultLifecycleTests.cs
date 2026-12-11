using System.Security.Cryptography;
using TheVault.Cli;
using TheVault.Models;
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
        Assert.True(File.Exists(vault.IndexPath));
        Assert.StartsWith("index-", vault.ReadMetadata().IndexFile);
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
    public async Task EditorSave_RejectsConflictingWritesAndDoesNotRecreateDeletedFile()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        const string path = "/root/editor.txt";
        CommandLine cli = vault.Cli("write", ("vpath", path));
        VaultService service = new();
        await service.WriteEditedFileBytesAsync(cli, "original"u8.ToArray(), expectedSha256: null);
        var samePath = await Assert.ThrowsAsync<VaultFileConflictException>(() =>
            service.WriteEditedFileBytesAsync(cli, "duplicate"u8.ToArray(), expectedSha256: null));
        Assert.True(samePath.Creating);

        byte[] fingerprint = SHA256.HashData("original"u8);
        async Task<bool> TryEdit(byte[] bytes)
        {
            try
            {
                await service.WriteEditedFileBytesAsync(cli, bytes, fingerprint);
                return true;
            }
            catch (VaultFileConflictException) { return false; }
        }

        bool[] saved = await Task.WhenAll(TryEdit("first"u8.ToArray()), TryEdit("second"u8.ToArray()));
        Assert.Single(saved, value => value);
        Assert.Equal(saved[0] ? "first" : "second", await vault.ReadTextAsync(path));

        await vault.RunAsync("delete", ("vpath", path));
        var removed = await Assert.ThrowsAsync<VaultFileConflictException>(() =>
            service.WriteEditedFileBytesAsync(cli, "recreated"u8.ToArray(), fingerprint));
        Assert.False(removed.Creating);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ReadFileBytesAsync(vault.Cli("cat", ("vpath", path))));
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
