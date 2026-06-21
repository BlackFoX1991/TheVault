using System.Text;
using TheVault.Cli;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

public sealed class RotationRecoveryTests
{
    [Fact]
    public async Task InterruptedRotation_WithMarker_RollsBackOnNextOpen()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.WriteTextAsync("/root/a.txt", "original");

        string metadataPath = Path.Combine(vault.VaultPath, "vault.json");
        byte[] goodMetadata = await File.ReadAllBytesAsync(metadataPath);

        // Simulate the start of a rotation (snapshot + marker), then a crash that left vault.json
        // half-rewritten / corrupt.
        VaultRotationRecovery.Backup(vault.VaultPath);
        await File.WriteAllTextAsync(metadataPath, "{ this is no longer valid json", Encoding.UTF8);

        // The next open must roll the canonical state back to the snapshot.
        VaultRotationRecovery.RecoverIfNeeded(vault.VaultPath);

        Assert.Equal(goodMetadata, await File.ReadAllBytesAsync(metadataPath));
        Assert.False(Directory.Exists(Path.Combine(vault.VaultPath, ".rotatebak")));

        // And the vault still reads with the original password / content.
        Assert.Equal("original", await vault.ReadTextAsync("/root/a.txt"));
    }

    [Fact]
    public async Task CommittedRotation_DiscardsSnapshot()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();

        VaultRotationRecovery.Backup(vault.VaultPath);
        Assert.True(Directory.Exists(Path.Combine(vault.VaultPath, ".rotatebak")));

        VaultRotationRecovery.Commit(vault.VaultPath);
        Assert.False(Directory.Exists(Path.Combine(vault.VaultPath, ".rotatebak")));
    }

    [Fact]
    public async Task ChangeVaultPassword_RoundtripsUnderNewPassword_AndOldPasswordFails()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.WriteTextAsync("/root/a.txt", "payload");

        const string newPassword = "a brand new vault password";
        await vault.RunAsync("change-password", ("new-pass", newPassword));

        // Reading under the new password succeeds. Note: change-password rotates only the VAULT
        // password; the RSA key file keeps its original (key) password, so the open needs both.
        CommandLine newCli = CommandLine.From("cat", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["path"] = vault.VaultPath,
            ["pass"] = newPassword,
            ["key-pass"] = TestVault.Password,
            ["vpath"] = "/root/a.txt",
        });
        byte[] bytes = await new VaultService().ReadFileBytesAsync(newCli);
        Assert.Equal("payload", Encoding.UTF8.GetString(bytes));

        // ...and the old password no longer opens the vault.
        await Assert.ThrowsAsync<InvalidDataException>(() => vault.ReadTextAsync("/root/a.txt"));
    }
}
