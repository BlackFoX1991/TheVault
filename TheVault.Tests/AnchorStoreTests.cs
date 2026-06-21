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

    private static VaultMetadata Meta(long generation, string headHash) => new()
    {
        VaultId = "vault-under-test",
        Generation = generation,
        JournalHeadHash = headHash,
    };

    [Fact]
    public void MissingAnchor_IsTrustOnFirstUse_DoesNotThrow()
    {
        VaultAnchorStore.VerifyNoRollback(_keyPath, _vaultKey, Meta(1, "h1"));
    }

    [Fact]
    public void GenerationRegression_IsDetectedAsRollback()
    {
        VaultAnchorStore.Record(_keyPath, _vaultKey, Meta(5, "h5"));

        InvalidDataException ex = Assert.Throws<InvalidDataException>(
            () => VaultAnchorStore.VerifyNoRollback(_keyPath, _vaultKey, Meta(3, "h3")));
        Assert.Contains("Rollback", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SameGenerationDifferentHead_IsDetectedAsFork()
    {
        VaultAnchorStore.Record(_keyPath, _vaultKey, Meta(5, "h5"));

        Assert.Throws<InvalidDataException>(
            () => VaultAnchorStore.VerifyNoRollback(_keyPath, _vaultKey, Meta(5, "different-head")));
    }

    [Fact]
    public void CurrentOrForwardGeneration_DoesNotThrow()
    {
        VaultAnchorStore.Record(_keyPath, _vaultKey, Meta(5, "h5"));

        VaultAnchorStore.VerifyNoRollback(_keyPath, _vaultKey, Meta(5, "h5"));
        VaultAnchorStore.VerifyNoRollback(_keyPath, _vaultKey, Meta(6, "h6"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }
}
