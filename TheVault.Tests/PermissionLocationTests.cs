using TheVault.Security;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// Access follows the location: moving a file drops the inherited access of its old folders and adds
/// that of the new ones; direct grants stay with the file; a copy is a new file shared like any file
/// created at the destination.
/// </summary>
public sealed class PermissionLocationTests
{
    private static async Task<(TestVault Vault, TestVault.UserKey Bob)> CreateVaultAsync()
    {
        TestVault vault = await TestVault.CreateInitializedAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        await vault.RunAsync("mkdir", ("vpath", "/root/shared"));
        await vault.RunAsync("mkdir", ("vpath", "/root/private"));
        await vault.RunAsync("grant", ("vpath", "/root/shared"), ("user-public", bob.PublicKeyPath), ("rights", "read,list"));
        return (vault, bob);
    }

    [Fact]
    public async Task MoveIntoPrivateFolder_RemovesInheritedAccess()
    {
        (TestVault vault, TestVault.UserKey bob) = await CreateVaultAsync();
        using (vault)
        {
            await vault.WriteTextAsync("/root/shared/secret.txt", "top secret");
            Assert.Equal("top secret", await vault.ReadTextAsAsync(bob, "/root/shared/secret.txt"));

            await vault.RunAsync("move", ("from", "/root/shared/secret.txt"), ("to", "/root/private/secret.txt"));

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => vault.ReadTextAsAsync(bob, "/root/private/secret.txt"));
            Assert.Equal("top secret", await vault.ReadTextAsync("/root/private/secret.txt"));
        }
    }

    [Fact]
    public async Task MovingAFolder_RecomputesAccessForEverythingInside()
    {
        (TestVault vault, TestVault.UserKey bob) = await CreateVaultAsync();
        using (vault)
        {
            await vault.RunAsync("mkdir", ("vpath", "/root/private/project"));
            await vault.RunAsync("mkdir", ("vpath", "/root/private/project/deep"));
            await vault.WriteTextAsync("/root/private/project/deep/plan.txt", "the plan");
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => vault.ReadTextAsAsync(bob, "/root/private/project/deep/plan.txt"));

            await vault.RunAsync("move", ("from", "/root/private/project"), ("to", "/root/shared/project"));
            Assert.Equal("the plan", await vault.ReadTextAsAsync(bob, "/root/shared/project/deep/plan.txt"));

            await vault.RunAsync("move", ("from", "/root/shared/project"), ("to", "/root/private/project"));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => vault.ReadTextAsAsync(bob, "/root/private/project/deep/plan.txt"));
        }
    }

    [Fact]
    public async Task CopyIntoSharedFolder_SharesTheCopyOnly()
    {
        (TestVault vault, TestVault.UserKey bob) = await CreateVaultAsync();
        using (vault)
        {
            await vault.WriteTextAsync("/root/private/doc.txt", "copied text");
            await vault.RunAsync("copy", ("from", "/root/private/doc.txt"), ("to", "/root/shared/doc.txt"));

            Assert.Equal("copied text", await vault.ReadTextAsAsync(bob, "/root/shared/doc.txt"));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => vault.ReadTextAsAsync(bob, "/root/private/doc.txt"));
            Assert.Contains(await vault.RunAsync("verify"), line => line.Contains("2 file(s) authenticated", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task CopyOutOfSharedFolder_IsNotShared()
    {
        (TestVault vault, TestVault.UserKey bob) = await CreateVaultAsync();
        using (vault)
        {
            await vault.WriteTextAsync("/root/shared/doc.txt", "shared text");
            await vault.RunAsync("copy", ("from", "/root/shared/doc.txt"), ("to", "/root/private/doc.txt"));

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => vault.ReadTextAsAsync(bob, "/root/private/doc.txt"));
            Assert.Equal("shared text", await vault.ReadTextAsync("/root/private/doc.txt"));
        }
    }

    [Fact]
    public async Task DirectGrant_SurvivesAMove()
    {
        (TestVault vault, TestVault.UserKey bob) = await CreateVaultAsync();
        using (vault)
        {
            await vault.WriteTextAsync("/root/private/note.txt", "for bob");
            await vault.RunAsync("grant", ("vpath", "/root/private/note.txt"), ("user-public", bob.PublicKeyPath), ("rights", "read"));
            await vault.RunAsync("mkdir", ("vpath", "/root/private/archive"));

            await vault.RunAsync("move", ("from", "/root/private/note.txt"), ("to", "/root/private/archive/note.txt"));

            Assert.Equal("for bob", await vault.ReadTextAsAsync(bob, "/root/private/archive/note.txt"));
        }
    }

    [Fact]
    public async Task MoveThatWouldNeedAnUnreadableFileKey_IsRefused_AndChangesNothing()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        TestVault.UserKey carol = await vault.CreateUserKeyAsync("carol");
        await vault.RunAsync("mkdir", ("vpath", "/root/inbox"));
        await vault.RunAsync("mkdir", ("vpath", "/root/team"));
        // Bob may tidy the inbox and drop files into the team folder, but cannot read anything.
        await vault.RunAsync("grant", ("vpath", "/root/inbox"), ("user-public", bob.PublicKeyPath), ("rights", "list,delete"));
        await vault.RunAsync("grant", ("vpath", "/root/team"), ("user-public", bob.PublicKeyPath), ("rights", "create"));
        await vault.RunAsync("grant", ("vpath", "/root/team"), ("user-public", carol.PublicKeyPath), ("rights", "read,list"));
        await vault.WriteTextAsync("/root/inbox/report.txt", "quarterly numbers");
        string[] objectsBefore = Directory.GetFiles(Path.Combine(vault.VaultPath, "objects"));

        // Carol would need a slot, which needs the file key; Bob does not have it.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            vault.RunAsAsync(bob, "move", ("from", "/root/inbox/report.txt"), ("to", "/root/team/report.txt")));

        Assert.Equal("quarterly numbers", await vault.ReadTextAsync("/root/inbox/report.txt"));
        Assert.Equal(objectsBefore, Directory.GetFiles(Path.Combine(vault.VaultPath, "objects")));
        Assert.Contains(await vault.RunAsync("verify"), line => line.Contains("1 file(s) authenticated", StringComparison.Ordinal));
    }

    [Fact]
    public async Task LegacySlotsWithoutOrigin_AreClassifiedFromTheOldLocation()
    {
        (TestVault vault, TestVault.UserKey bob) = await CreateVaultAsync();
        using (vault)
        {
            await vault.WriteTextAsync("/root/shared/inherited.txt", "via folder");
            await vault.WriteTextAsync("/root/private/direct.txt", "granted on the file");
            await vault.RunAsync("grant", ("vpath", "/root/private/direct.txt"), ("user-public", bob.PublicKeyPath), ("rights", "read"));

            // Make every slot look like one written before origins existed.
            await VaultService.MutateStateAsInsiderAsync(vault.VaultPath, TestVault.Password, (_, index) =>
            {
                foreach (string path in new[] { "/root/shared/inherited.txt", "/root/private/direct.txt" })
                {
                    foreach (Models.KeySlot slot in index.Nodes[path].KeySlots.Values)
                    {
                        slot.Origin = null;
                    }
                }
            });

            await vault.RunAsync("move", ("from", "/root/shared/inherited.txt"), ("to", "/root/private/inherited.txt"));
            await vault.RunAsync("mkdir", ("vpath", "/root/private/sub"));
            await vault.RunAsync("move", ("from", "/root/private/direct.txt"), ("to", "/root/private/sub/direct.txt"));

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => vault.ReadTextAsAsync(bob, "/root/private/inherited.txt"));
            Assert.Equal("granted on the file", await vault.ReadTextAsAsync(bob, "/root/private/sub/direct.txt"));
        }
    }

    [Fact]
    public async Task NodeDetails_ListOnlyDirectGrantsAsDirect()
    {
        (TestVault vault, TestVault.UserKey bob) = await CreateVaultAsync();
        using (vault)
        {
            await vault.WriteTextAsync("/root/shared/a.txt", "a");
            string bobId = CryptoService.Sha256Hex(await File.ReadAllTextAsync(bob.PublicKeyPath));

            Models.VaultNodeDetails details = await new VaultService().GetNodeDetailsAsync(vault.Cli("details", ("vpath", "/root/shared/a.txt")));

            Assert.DoesNotContain(details.DirectPermissions, permission => permission.UserId == bobId);
            Assert.Contains(details.InheritedPermissions, permission => permission.UserId == bobId);
        }
    }
}
