using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TheVault.Models;
using TheVault.Security;
using TheVault.Serialization;
using TheVault.Services;
using TheVault.Vfs;
using Xunit;

namespace TheVault.Tests;

public sealed class FileVerificationTests
{
    [Fact]
    public async Task Verify_AuthenticatesEmptyAndCompressedFiles()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        VaultService service = new();
        await service.WriteFileBytesAsync(vault.Cli("write", ("vpath", "/root/empty.txt")), []);
        await vault.WriteTextAsync("/root/compressed.txt", new string('A', 128 * 1024));

        Assert.Contains(await vault.RunAsync("verify"), line => line.Contains("2 file(s) authenticated", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("truncated")]
    [InlineData("corrupt")]
    [InlineData("extra bytes")]
    public async Task Verify_RejectsInvalidReferencedObject(string fault)
    {
        using TestVault vault = await TestVault.CreateInitializedAsync(compress: false);
        const string filePath = "/root/example.txt";
        await vault.WriteTextAsync(filePath, "Object integrity fixture");
        string objectPath = Assert.Single(Directory.GetFiles(Path.Combine(vault.VaultPath, "objects")));

        if (fault == "missing")
        {
            File.Delete(objectPath);
        }
        else
        {
            byte[] bytes = await File.ReadAllBytesAsync(objectPath);
            byte[] changed = fault switch
            {
                "truncated" => bytes[..^1],
                "extra bytes" => [.. bytes, 0],
                _ => bytes,
            };
            if (fault == "corrupt")
            {
                changed[^1] ^= 1;
            }

            await File.WriteAllBytesAsync(objectPath, changed);
        }

        InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() => vault.RunAsync("verify"));
        Assert.Contains(filePath, error.Message);
    }

    [Fact]
    public async Task Verify_WithRestrictedKeyChecksPresenceWithoutDisclosingPaths()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        const string hiddenFile = "/root/private.txt";
        await vault.WriteTextAsync(hiddenFile, "Private fixture");
        string hiddenObject = Assert.Single(Directory.GetFiles(Path.Combine(vault.VaultPath, "objects")));
        await vault.WriteTextAsync("/root/shared.txt", "Shared fixture");

        VaultService service = new();
        string memberKey = Path.Combine(vault.Root, "member.key.json");
        await service.KeyGenAsync(vault.Cli("keygen", ("key", memberKey), ("bits", "2048")));
        await service.GrantAsync(vault.Cli("grant", ("vpath", "/root/shared.txt"),
            ("user-public", CryptoService.GetPublicKeySidecarPath(memberKey)), ("rights", "read")));

        List<string> report = await vault.RunAsync("verify", ("key", memberKey));
        Assert.Contains(report, line => line.Contains("1 file(s) authenticated", StringComparison.Ordinal));
        Assert.Contains(report, line => line.Contains("1 file(s) checked for presence only", StringComparison.Ordinal));
        Assert.DoesNotContain(report, line => line.Contains(hiddenFile, StringComparison.Ordinal));

        File.Delete(hiddenObject);
        InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() => vault.RunAsync("verify", ("key", memberKey)));
        Assert.Contains("without read permission", error.Message);
        Assert.DoesNotContain(hiddenFile, error.ToString());
        Assert.DoesNotContain(Path.GetFileName(hiddenObject), error.ToString());
    }

    [Fact]
    public async Task Verify_AuthenticatesLegacyJsonObject()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        const string filePath = "/root/legacy.txt";
        // The name the first versions gave their JSON objects.
        string legacyName = Guid.NewGuid().ToString("N") + ".blob.json";
        byte[] content = Encoding.UTF8.GetBytes("Legacy JSON fixture");
        await vault.WriteTextAsync(filePath, Encoding.UTF8.GetString(content));

        // Point the node at a legacy JSON object, committed like a pre-v0.5 vault would have it (from before
        // content signatures, so without a fingerprint).
        KeySlot? ownerSlot = null;
        await VaultService.MutateStateAsInsiderAsync(vault.VaultPath, TestVault.Password,
            (_, index) => ownerSlot = Assert.Single(index.Nodes[filePath].KeySlots).Value, commit: false);
        using RSA rsa = CryptoService.LoadPrivateKey(vault.KeyPath, TestVault.Password);
        byte[] fileKey = CryptoService.UnwrapKeyWithPrivateKey(ownerSlot!.WrappedKeyBase64, rsa);
        EncryptedPacket packet = VaultCompressionService.CreateEncryptedFilePacket(filePath, fileKey, content);
        string legacyObject = Path.Combine(vault.VaultPath, "objects", legacyName);
        await File.WriteAllTextAsync(legacyObject, JsonSerializer.Serialize(packet, JsonOptions.Pretty));
        await VaultService.MutateStateAsInsiderAsync(vault.VaultPath, TestVault.Password, (_, index) =>
        {
            VfsNode node = index.Nodes[filePath];
            node.ObjectName = legacyName;
            node.ObjectBindingId = null;
            node.ObjectSha256 = null;
            node.ContentSignature = null;
        });

        Assert.Contains(await vault.RunAsync("verify"), line => line.Contains("1 file(s) authenticated", StringComparison.Ordinal));
        packet.TagBase64 = Convert.ToBase64String(new byte[16]);
        await File.WriteAllTextAsync(legacyObject, JsonSerializer.Serialize(packet, JsonOptions.Pretty));
        await Assert.ThrowsAsync<InvalidDataException>(() => vault.RunAsync("verify"));
    }

    [Fact]
    public async Task Verify_CanBeCanceledBeforeScanningContents()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.WriteTextAsync("/root/example.txt", "Cancellation fixture");
        using CancellationTokenSource cancellation = new();
        using IDisposable output = VaultOutput.Redirect(message =>
        {
            if (message == "Checking referenced file objects...")
            {
                cancellation.Cancel();
            }
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new VaultService().VerifyAsync(vault.Cli("verify"), cancellation.Token));
    }
}
