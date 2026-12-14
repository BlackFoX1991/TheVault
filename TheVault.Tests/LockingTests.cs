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

    [Fact]
    public async Task LockEntries_AreReleasedWhenNobodyUsesThem()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/a"));
        Assert.False(VaultAccessCoordinator.IsTracked(vault.VaultPath));

        IAsyncDisposable reader = await VaultAccessCoordinator.AcquireReadAsync(vault.VaultPath);
        Task<IAsyncDisposable> writer = VaultAccessCoordinator.AcquireWriteAsync(vault.VaultPath);
        Assert.True(VaultAccessCoordinator.IsTracked(vault.VaultPath));
        await reader.DisposeAsync();
        Assert.True(VaultAccessCoordinator.IsTracked(vault.VaultPath)); // the writer still waits or holds it
        await (await writer.WaitAsync(TimeSpan.FromSeconds(30))).DisposeAsync();
        Assert.False(VaultAccessCoordinator.IsTracked(vault.VaultPath));

        using var cancel = new CancellationTokenSource();
        IAsyncDisposable held = await VaultAccessCoordinator.AcquireWriteAsync(vault.VaultPath);
        Task<IAsyncDisposable> waiting = VaultAccessCoordinator.AcquireReadAsync(vault.VaultPath, cancel.Token);
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        await held.DisposeAsync();
        Assert.False(VaultAccessCoordinator.IsTracked(vault.VaultPath));
    }
}
