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
}
