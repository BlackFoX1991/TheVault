using TheVault.Models;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// A wrong key password names the key file that was tried, so a caller (the GUI's open dialog in
/// particular) can show which key was used instead of a generic authentication error.
/// </summary>
public sealed class KeyPasswordTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WrongKeyPassword_NamesTheKeyFile(bool cacheCredentials)
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        var wrong = bob with { Password = "not bob's key password" };

        using VaultService service = new(cacheCredentials);
        using IDisposable quiet = VaultOutput.Redirect(_ => { });
        KeyPasswordException error = await Assert.ThrowsAsync<KeyPasswordException>(
            () => service.ListAsync(vault.CliAs(wrong, "ls", ("vpath", "/"))));

        Assert.Equal(Path.GetFullPath(bob.KeyPath), Path.GetFullPath(error.KeyPath!));
        Assert.Contains(Path.GetFileName(bob.KeyPath), error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RightKeyPassword_GetsPastTheKey()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");

        // The key opens; what stops Bob now is the missing 'list' right, not the key password.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => vault.RunAsAsync(bob, "ls", ("vpath", "/")));
    }
}
