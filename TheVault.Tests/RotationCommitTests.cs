using System.Text;
using TheVault.Cli;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// Crash windows around the password-rotation snapshot: discarding a snapshot must never be able to
/// resurrect part of it, and a restore may only write back the files a rotation actually rewrites.
/// </summary>
public sealed class RotationCommitTests
{
    private const string NewPassword = "a brand new vault password";

    private static string BackupDir(TestVault vault) => Path.Combine(vault.VaultPath, ".rotatebak");

    [Fact]
    public async Task CrashWhileDiscardingSnapshot_LeavesRotatedVaultIntact()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.WriteTextAsync("/root/a.txt", "payload");
        string oldMetadata = await File.ReadAllTextAsync(Path.Combine(vault.VaultPath, "vault.json"));
        Dictionary<string, byte[]> oldSegments = Directory.GetFiles(Path.Combine(vault.VaultPath, "segments"))
            .ToDictionary(file => Path.GetFileName(file), File.ReadAllBytes);

        await vault.RunAsync("change-password", ("new-pass", NewPassword));

        // A v0.8 rotation deleted its marker first. Simulate power loss right after that: the rest of
        // the old snapshot is still on disk, but without a marker.
        Directory.CreateDirectory(Path.Combine(BackupDir(vault), "segments"));
        await File.WriteAllTextAsync(Path.Combine(BackupDir(vault), "vault.json"), oldMetadata);
        foreach ((string name, byte[] bytes) in oldSegments)
        {
            await File.WriteAllBytesAsync(Path.Combine(BackupDir(vault), "segments", name), bytes);
        }

        Assert.Equal("payload", await ReadWithNewPasswordAsync(vault, "/root/a.txt"));
        Assert.False(Directory.Exists(BackupDir(vault)));
    }

    [Fact]
    public async Task Restore_IgnoresFilesOutsideTheRotatedStateSet()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        byte[] keyBefore = await File.ReadAllBytesAsync(vault.KeyPath);

        VaultRotationRecovery.Backup(vault.VaultPath);
        Directory.CreateDirectory(Path.Combine(BackupDir(vault), "keys"));
        await File.WriteAllTextAsync(Path.Combine(BackupDir(vault), "keys", "owner.key.json"), "planted", Encoding.UTF8);
        await File.WriteAllTextAsync(Path.Combine(BackupDir(vault), "planted.txt"), "planted", Encoding.UTF8);

        VaultRotationRecovery.RecoverIfNeeded(vault.VaultPath);

        Assert.Equal(keyBefore, await File.ReadAllBytesAsync(vault.KeyPath));
        Assert.False(File.Exists(Path.Combine(vault.VaultPath, "planted.txt")));
        Assert.False(Directory.Exists(BackupDir(vault)));
    }

    [Theory]
    [InlineData("vault.json", true)]
    [InlineData("index.enc", true)]
    [InlineData("journal\\journal.log", true)]
    [InlineData("segments/0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef.seg", true)]
    [InlineData("segments/../keys/owner.key.json", false)]
    [InlineData("segments/ABCDEF.seg", false)]
    [InlineData("keys/owner.key.anchors.json", false)]
    [InlineData("rotation.marker", false)]
    public void IsRestorableStateFile_OnlyAcceptsRotatedFiles(string relative, bool expected)
    {
        Assert.Equal(expected, VaultRotationRecovery.IsRestorableStateFile(relative));
    }

    private static async Task<string> ReadWithNewPasswordAsync(TestVault vault, string vpath)
    {
        CommandLine cli = CommandLine.From("cat", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["path"] = vault.VaultPath,
            ["pass"] = NewPassword,
            ["key-pass"] = TestVault.Password,
            ["vpath"] = vpath,
        });
        return Encoding.UTF8.GetString(await new VaultService().ReadFileBytesAsync(cli));
    }
}
