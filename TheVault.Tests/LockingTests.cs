using System.Text;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>Every command that reads vault state takes the vault lock, and rotation recovery runs under it.</summary>
public sealed class LockingTests
{
    [Theory]
    [InlineData("info")]
    [InlineData("ls")]
    [InlineData("tree")]
    [InlineData("users")]
    public async Task ReadCommands_WaitForAHeldWriteLock(string command)
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();

        IAsyncDisposable writer = await VaultAccessCoordinator.AcquireWriteAsync(vault.VaultPath);
        Task<List<string>> read = Task.Run(() => vault.RunAsync(command, ("vpath", "/")));
        await Task.Delay(300);
        Assert.False(read.IsCompleted, $"'{command}' ran while another operation held the write lock.");

        await writer.DisposeAsync();
        Assert.NotEmpty(await read.WaitAsync(TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public async Task PendingRotationRollback_IsCompletedBeforeARead()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.WriteTextAsync("/root/a.txt", "original");

        VaultRotationRecovery.Backup(vault.VaultPath);
        await File.WriteAllTextAsync(Path.Combine(vault.VaultPath, "vault.json"), "{ half-rotated", Encoding.UTF8);

        Assert.Equal("original", await vault.ReadTextAsync("/root/a.txt"));
        Assert.False(Directory.Exists(Path.Combine(vault.VaultPath, ".rotatebak")));
    }
}
