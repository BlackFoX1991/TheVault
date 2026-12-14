using TheVault.Models;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

public sealed class SessionPolicyTests
{
    [Fact]
    public async Task OwnerPolicyPersistsAndTruncationIsRejected()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        VaultService service = new();
        var command = vault.Cli("session-policy");
        Assert.Equal(new VaultSessionPolicyStatus(new(5, 15), true), await service.GetSessionPolicyAsync(command));

        await service.SetSessionPolicyAsync(command, new(3, 10));
        await vault.WriteTextAsync("/root/file.txt", "content");
        var updated = new VaultSessionPolicy(7, 45);
        await service.SetSessionPolicyAsync(command, updated);
        Assert.Equal(new VaultSessionPolicyStatus(updated, true), await new VaultService().GetSessionPolicyAsync(command));
        await vault.RunAsync("verify");

        string path = Path.Combine(vault.VaultPath, "journal", "journal.log");
        string[] entries = await File.ReadAllLinesAsync(path);
        await File.WriteAllLinesAsync(path, entries[..^1]);
        await Assert.ThrowsAsync<InvalidDataException>(() => service.GetSessionPolicyAsync(command));
    }

    [Fact]
    public async Task NonOwnerAndInvalidLimitsCannotChangePolicy()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        VaultService service = new();
        string memberKey = Path.Combine(vault.Root, "member.key.json");
        await service.KeyGenAsync(vault.Cli("keygen", ("key", memberKey), ("bits", "2048")));
        var memberCommand = vault.Cli("session-policy", ("key", memberKey));

        Assert.Equal(new VaultSessionPolicyStatus(VaultSessionPolicy.Default, false), await service.GetSessionPolicyAsync(memberCommand));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SetSessionPolicyAsync(memberCommand, new(1, 10)));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.SetSessionPolicyAsync(vault.Cli("session-policy"), new(10, 5)));
        Assert.Equal(VaultSessionPolicy.Default, (await service.GetSessionPolicyAsync(vault.Cli("session-policy"))).Policy);
    }

    [Fact]
    public async Task LaterRecords_AreReadIncrementally_AndStillChecked()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        VaultService service = new();
        var command = vault.Cli("session-policy");
        await service.SetSessionPolicyAsync(command, new(3, 10));
        Assert.Equal(new VaultSessionPolicy(3, 10), (await service.GetSessionPolicyAsync(command)).Policy);

        // Records added after the first read are read on their own; a newer policy among them wins.
        await vault.WriteTextAsync("/root/file.txt", "content");
        await service.SetSessionPolicyAsync(command, new(6, 30));
        Assert.Equal(new VaultSessionPolicy(6, 30), (await service.GetSessionPolicyAsync(command)).Policy);

        // A damaged record in the part read incrementally is still found.
        await vault.WriteTextAsync("/root/file.txt", "more");
        string path = Path.Combine(vault.VaultPath, "journal", "journal.log");
        byte[] bytes = await File.ReadAllBytesAsync(path);
        int last = Array.LastIndexOf(bytes, (byte)'\n', bytes.Length - 2);
        bytes[last + 20] = (byte)(bytes[last + 20] == (byte)'A' ? 'B' : 'A');
        await File.WriteAllBytesAsync(path, bytes);
        await Assert.ThrowsAsync<InvalidDataException>(() => service.GetSessionPolicyAsync(command));
    }
}
