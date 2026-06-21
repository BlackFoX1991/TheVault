using System.Reflection;

namespace TheVault;

/// <summary>
/// Single source of truth for the displayed product version. The number itself is defined centrally in
/// <c>Directory.Build.props</c> and baked into the assembly; this reads it back so the CLI and GUI show
/// the exact same value.
/// </summary>
public static class VaultVersion
{
    /// <summary>The plain version number, e.g. <c>0.7.0</c> (without any build-metadata suffix).</summary>
    public static string Number { get; } = Resolve();

    /// <summary>The version prefixed for display, e.g. <c>v0.7.0</c>.</summary>
    public static string Display => "v" + Number;

    private static string Resolve()
    {
        Assembly assembly = typeof(VaultVersion).Assembly;
        string? informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            // Strip the "+<commit-sha>" source-revision suffix MSBuild appends.
            int plus = informational.IndexOf('+');
            return plus >= 0 ? informational[..plus] : informational;
        }

        Version version = assembly.GetName().Version ?? new Version(0, 0, 0);
        return $"{version.Major}.{version.Minor}.{version.Build}";
    }
}
