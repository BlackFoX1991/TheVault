namespace TheVault.WinForms;

public sealed class GrantPermissionRequest
{
    public GrantPermissionRequest(string publicKeyPath, string? displayName, IReadOnlyList<string> rights)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(publicKeyPath);
        ArgumentNullException.ThrowIfNull(rights);

        PublicKeyPath = publicKeyPath;
        DisplayName = string.IsNullOrWhiteSpace(displayName) ? null : displayName.Trim();
        Rights = rights;
    }

    public string PublicKeyPath { get; }

    public string? DisplayName { get; }

    public IReadOnlyList<string> Rights { get; }

    public string RightsText => string.Join(",", Rights);
}
