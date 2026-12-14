using TheVault.Models;
using TheVault.Security;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

public sealed class AnchorStoreTests : IDisposable
{
    private readonly string _dir;
    private readonly string _keyPath;
    private readonly byte[] _vaultKey = CryptoService.RandomBytes(32);

    public AnchorStoreTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "thevault-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _keyPath = Path.Combine(_dir, "owner.key.json");
    }

    private static VaultMetadata Meta(long generation, string headHash, string ownerId = "owner-a") => new()
    {
        VaultId = "vault-under-test",
        Generation = generation,
        JournalHeadHash = headHash,
        OwnerId = ownerId,
    };

    private string AnchorPath => Path.Combine(_dir, "owner.key.anchors.json");

    [Fact]
    public void MissingAnchor_IsTrustOnFirstUse_DoesNotThrow()
    {
        VaultAnchorStore.VerifyNoRollback(_keyPath, _vaultKey, Meta(1, "h1"));
    }

    [Fact]
    public async Task GenerationRegression_IsDetectedAsRollback()
    {
        await VaultAnchorStore.RecordAsync(_keyPath, _vaultKey, Meta(5, "h5"));

        InvalidDataException ex = Assert.Throws<InvalidDataException>(
            () => VaultAnchorStore.VerifyNoRollback(_keyPath, _vaultKey, Meta(3, "h3")));
        Assert.Contains("Rollback", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SameGenerationDifferentHead_IsDetectedAsFork()
    {
        await VaultAnchorStore.RecordAsync(_keyPath, _vaultKey, Meta(5, "h5"));

        Assert.Throws<InvalidDataException>(
            () => VaultAnchorStore.VerifyNoRollback(_keyPath, _vaultKey, Meta(5, "different-head")));
    }

    [Fact]
    public async Task CurrentOrForwardGeneration_DoesNotThrow()
    {
        await VaultAnchorStore.RecordAsync(_keyPath, _vaultKey, Meta(5, "h5"));

        VaultAnchorStore.VerifyNoRollback(_keyPath, _vaultKey, Meta(5, "h5"));
        VaultAnchorStore.VerifyNoRollback(_keyPath, _vaultKey, Meta(6, "h6"));
    }

    [Fact]
    public async Task ChangedOwner_IsDetected()
    {
        await VaultAnchorStore.RecordAsync(_keyPath, _vaultKey, Meta(5, "h5", ownerId: "owner-a"));

        InvalidDataException ex = Assert.Throws<InvalidDataException>(
            () => VaultAnchorStore.VerifyNoRollback(_keyPath, _vaultKey, Meta(6, "h6", ownerId: "owner-b")));
        Assert.Contains("Owner key changed", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LegacyAnchor_IsVerified_ThenUpgradedWithOwnerPin()
    {
        // A v1 entry as written by v0.8: no version/owner fields, MAC over "vaultId|gen|head".
        byte[] macKey = CryptoService.DeriveSubKey(_vaultKey, "TheVault.AnchorMac:v1:vault-under-test");
        string mac = CryptoService.ComputeMac(macKey, System.Text.Encoding.UTF8.GetBytes("vault-under-test|5|h5"));
        File.WriteAllText(AnchorPath, $$"""{ "vault-under-test": { "generation": 5, "journalHeadHash": "h5", "macBase64": "{{mac}}" } }""");

        Assert.Throws<InvalidDataException>(() => VaultAnchorStore.VerifyNoRollback(_keyPath, _vaultKey, Meta(4, "h4")));
        VaultAnchorStore.VerifyNoRollback(_keyPath, _vaultKey, Meta(6, "h6", ownerId: "anyone"));

        await VaultAnchorStore.RecordAsync(_keyPath, _vaultKey, Meta(6, "h6", ownerId: "owner-a"));
        Assert.Contains("\"ownerId\": \"owner-a\"", File.ReadAllText(AnchorPath), StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => VaultAnchorStore.VerifyNoRollback(_keyPath, _vaultKey, Meta(7, "h7", ownerId: "owner-b")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }
}
