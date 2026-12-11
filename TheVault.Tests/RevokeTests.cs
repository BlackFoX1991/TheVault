using System.Security.Cryptography;
using TheVault.Models;
using TheVault.Security;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

public sealed class RevokeTests
{
    private static async Task<(TestVault Vault, TestVault.UserKey Bob, string BobId)> CreateVaultAsync()
    {
        TestVault vault = await TestVault.CreateInitializedAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        await vault.RunAsync("mkdir", ("vpath", "/root/shared"));
        await vault.RunAsync("mkdir", ("vpath", "/root/private"));
        await vault.RunAsync("grant", ("vpath", "/root/shared"), ("user-public", bob.PublicKeyPath), ("rights", "read,list"), ("name", "bob"));
        return (vault, bob, CryptoService.Sha256Hex(await File.ReadAllTextAsync(bob.PublicKeyPath)));
    }

    [Fact]
    public async Task RevokeOnFolder_RemovesAccessToEverythingBelow()
    {
        (TestVault vault, TestVault.UserKey bob, _) = await CreateVaultAsync();
        using (vault)
        {
            await vault.RunAsync("mkdir", ("vpath", "/root/shared/sub"));
            await vault.WriteTextAsync("/root/shared/sub/a.txt", "a");
            Assert.Equal("a", await vault.ReadTextAsAsync(bob, "/root/shared/sub/a.txt"));

            await vault.RunAsync("revoke", ("vpath", "/root/shared"), ("user", "bob"));

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => vault.ReadTextAsAsync(bob, "/root/shared/sub/a.txt"));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => vault.RunAsAsync(bob, "ls", ("vpath", "/root/shared")));
        }
    }

    [Fact]
    public async Task RevokeDirectFileGrant_ByPublicKeyFile_RemovesAccess()
    {
        (TestVault vault, TestVault.UserKey bob, _) = await CreateVaultAsync();
        using (vault)
        {
            await vault.WriteTextAsync("/root/private/note.txt", "note");
            await vault.RunAsync("grant", ("vpath", "/root/private/note.txt"), ("user-public", bob.PublicKeyPath), ("rights", "read"));
            Assert.Equal("note", await vault.ReadTextAsAsync(bob, "/root/private/note.txt"));

            await vault.RunAsync("revoke", ("vpath", "/root/private/note.txt"), ("user", bob.PublicKeyPath));

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => vault.ReadTextAsAsync(bob, "/root/private/note.txt"));
        }
    }

    [Fact]
    public async Task RevokeDirectFileGrant_KeepsWhatIsStillInherited()
    {
        (TestVault vault, TestVault.UserKey bob, string bobId) = await CreateVaultAsync();
        using (vault)
        {
            await vault.WriteTextAsync("/root/shared/doc.txt", "v1");
            await vault.RunAsync("grant", ("vpath", "/root/shared/doc.txt"), ("user-public", bob.PublicKeyPath), ("rights", "read,write"));
            await vault.RunAsAsync(bob, "write", ("vpath", "/root/shared/doc.txt"), ("text", "v2 by bob"));

            await vault.RunAsync("revoke", ("vpath", "/root/shared/doc.txt"), ("user", bobId));

            Assert.Equal("v2 by bob", await vault.ReadTextAsAsync(bob, "/root/shared/doc.txt"));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                vault.RunAsAsync(bob, "write", ("vpath", "/root/shared/doc.txt"), ("text", "v3 by bob")));
        }
    }

    [Fact]
    public async Task InheritedOnlyAccess_MustBeRevokedOnTheFolder()
    {
        (TestVault vault, _, _) = await CreateVaultAsync();
        using (vault)
        {
            await vault.WriteTextAsync("/root/shared/doc.txt", "x");

            InvalidOperationException ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                vault.RunAsync("revoke", ("vpath", "/root/shared/doc.txt"), ("user", "bob")));
            Assert.Contains("/root/shared", ex.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task TheOwner_CannotBeRevoked()
    {
        (TestVault vault, _, _) = await CreateVaultAsync();
        using (vault)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => vault.RunAsync("revoke", ("vpath", "/root"), ("user", "owner")));
        }
    }

    [Fact]
    public async Task RevokeNeedsTheAdminRight()
    {
        (TestVault vault, TestVault.UserKey bob, _) = await CreateVaultAsync();
        using (vault)
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                vault.RunAsAsync(bob, "revoke", ("vpath", "/root/shared"), ("user", "bob")));
        }
    }

    [Fact]
    public async Task AfterRevokeAndRewrite_TheOldFileKeyNoLongerDecrypts()
    {
        (TestVault vault, TestVault.UserKey bob, string bobId) = await CreateVaultAsync();
        using (vault)
        {
            await vault.WriteTextAsync("/root/shared/doc.txt", "before");
            byte[] bobsOldKey = await UnwrapFileKeyAsync(vault, bob, bobId, "/root/shared/doc.txt");

            await vault.RunAsync("revoke", ("vpath", "/root/shared"), ("user", "bob"));
            await vault.WriteTextAsync("/root/shared/doc.txt", "after the revoke");

            VfsNodeSnapshot node = await SnapshotAsync(vault, "/root/shared/doc.txt");
            Assert.False(node.HasSlotFor(bobId));
            await Assert.ThrowsAnyAsync<CryptographicException>(() => VaultObjectStorageService.ReadObjectBytesAsync(
                Path.Combine(vault.VaultPath, "objects", node.ObjectName), node.BindingId, bobsOldKey, node.Size, CancellationToken.None));
            Assert.Equal("after the revoke", await vault.ReadTextAsync("/root/shared/doc.txt"));
        }
    }

    private sealed record VfsNodeSnapshot(string ObjectName, string BindingId, long Size, IReadOnlyCollection<string> SlotUsers)
    {
        public bool HasSlotFor(string userId) => SlotUsers.Contains(userId, StringComparer.OrdinalIgnoreCase);
    }

    private static async Task<VfsNodeSnapshot> SnapshotAsync(TestVault vault, string vpath)
    {
        VfsNodeSnapshot? snapshot = null;
        await VaultService.MutateStateAsInsiderAsync(vault.VaultPath, TestVault.Password, (_, index) =>
        {
            Vfs.VfsNode node = index.Nodes[vpath];
            snapshot = new VfsNodeSnapshot(node.ObjectName!, node.ObjectBindingId!, node.Size, node.KeySlots.Keys.ToList());
        }, commit: false);
        return snapshot!;
    }

    private static async Task<byte[]> UnwrapFileKeyAsync(TestVault vault, TestVault.UserKey user, string userId, string vpath)
    {
        KeySlot? slot = null;
        await VaultService.MutateStateAsInsiderAsync(vault.VaultPath, TestVault.Password,
            (_, index) => slot = index.Nodes[vpath].KeySlots[userId], commit: false);
        using VaultIdentity identity = VaultIdentity.Load(user.KeyPath, user.Password, allowRawPem: false);
        return identity.UnwrapFileKey(slot!);
    }
}
