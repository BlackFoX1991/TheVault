using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using TheVault.Cli;
using TheVault.Models;
using TheVault.Security;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// A caching service (one API client / REPL session) derives the vault key and decrypts the private key
/// once; an uncached service does both on every call.
/// </summary>
public sealed class SessionCacheTests
{
    private const string NewPassword = "a brand new vault password";

    private static async Task<int> CountDerivationsAsync(Func<Task> action)
    {
        StrongBox<int> counter = new();
        CryptoService.DeriveKeyCounter.Value = counter;
        try
        {
            await action();
            return counter.Value;
        }
        finally
        {
            CryptoService.DeriveKeyCounter.Value = null;
        }
    }

    private static Task<byte[]> ReadAsync(VaultService service, TestVault vault, string vpath, string? vaultPassword = null)
    {
        CommandLine cli = vault.Cli("cat", ("vpath", vpath));
        if (vaultPassword is not null)
        {
            cli.Options["pass"] = vaultPassword;
            cli.Options["key-pass"] = TestVault.Password;
        }

        return service.ReadFileBytesAsync(cli);
    }

    [Fact]
    public async Task CachingService_DerivesOncePerSession()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.WriteTextAsync("/root/a.txt", "payload");
        using VaultService service = new(cacheCredentials: true);

        int first = await CountDerivationsAsync(() => ReadAsync(service, vault, "/root/a.txt"));
        int later = await CountDerivationsAsync(async () =>
        {
            await ReadAsync(service, vault, "/root/a.txt");
            await service.WriteFileAsync(vault.Cli("write", ("vpath", "/root/a.txt"), ("text", "changed")));
            await ReadAsync(service, vault, "/root/a.txt");
        });

        Assert.Equal(2, first); // vault key + private key
        Assert.Equal(0, later);
        Assert.Equal("changed", System.Text.Encoding.UTF8.GetString(await ReadAsync(service, vault, "/root/a.txt")));
    }

    [Fact]
    public async Task UncachedService_DerivesOnEveryCall()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.WriteTextAsync("/root/a.txt", "payload");
        using VaultService service = new();

        int derivations = await CountDerivationsAsync(async () =>
        {
            await ReadAsync(service, vault, "/root/a.txt");
            await ReadAsync(service, vault, "/root/a.txt");
        });

        Assert.Equal(4, derivations);
    }

    [Fact]
    public async Task CachingService_HandlesParallelCalls()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.WriteTextAsync("/root/a.txt", "payload");
        using VaultService service = new(cacheCredentials: true);
        await ReadAsync(service, vault, "/root/a.txt");

        int derivations = await CountDerivationsAsync(async () =>
        {
            byte[][] results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => ReadAsync(service, vault, "/root/a.txt"))));
            Assert.All(results, bytes => Assert.Equal("payload", System.Text.Encoding.UTF8.GetString(bytes)));
        });

        Assert.Equal(0, derivations);
    }

    [Fact]
    public async Task WrongPassword_IsNotCached()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.WriteTextAsync("/root/a.txt", "payload");
        using VaultService service = new(cacheCredentials: true);

        await Assert.ThrowsAnyAsync<Exception>(() => ReadAsync(service, vault, "/root/a.txt", vaultPassword: "wrong password"));

        Assert.Equal("payload", System.Text.Encoding.UTF8.GetString(await ReadAsync(service, vault, "/root/a.txt")));
    }

    [Fact]
    public async Task PasswordRotationElsewhere_InvalidatesTheCachedVaultKey()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.WriteTextAsync("/root/a.txt", "payload");
        using VaultService service = new(cacheCredentials: true);
        await ReadAsync(service, vault, "/root/a.txt");

        await vault.RunAsync("change-password", ("new-pass", NewPassword));

        // The old password no longer opens the vault, even though its key is cached.
        await Assert.ThrowsAnyAsync<Exception>(() => ReadAsync(service, vault, "/root/a.txt"));
        int derivations = await CountDerivationsAsync(() => ReadAsync(service, vault, "/root/a.txt", NewPassword));
        Assert.Equal(1, derivations); // new vault key; the private key is still cached
    }

    [Fact]
    public async Task DisposedCache_HoldsNothing()
    {
        KdfInfo kdf = CryptoService.NewKdf();
        byte[] key = RandomNumberGenerator.GetBytes(32);
        VaultCredentialCache cache = new();
        cache.StoreVaultKey("vault", "password", kdf, key);
        Assert.Equal(key, cache.TryGetVaultKey("vault", "password", kdf));
        Assert.Null(cache.TryGetVaultKey("vault", "other password", kdf));

        cache.Dispose();

        Assert.Null(cache.TryGetVaultKey("vault", "password", kdf));
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => cache.GetIdentityAsync(vault.KeyPath, TestVault.Password, false, CancellationToken.None));
    }
}
