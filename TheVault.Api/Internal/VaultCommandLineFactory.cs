namespace TheVault.Api.Internal;

internal static class VaultCommandLineFactory
{
    public static CommandLine ForConnection(VaultConnectionOptions connection, string command, params (string Key, string? Value)[] options)
    {
        ArgumentNullException.ThrowIfNull(connection);
        return Create(command, BuildConnectionOptions(connection, options).ToArray());
    }

    public static CommandLine Create(string command, params (string Key, string? Value)[] options)
    {
        Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string key, string? value) in options)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                values[key] = value;
            }
        }
        return CommandLine.From(command, values);
    }

    private static IEnumerable<(string Key, string? Value)> BuildConnectionOptions(VaultConnectionOptions connection, IEnumerable<(string Key, string? Value)> options)
    {
        yield return ("path", connection.VaultPath);
        yield return ("pass", connection.VaultPassword);

        if (!string.IsNullOrWhiteSpace(connection.KeyPath))
        {
            yield return ("key", connection.KeyPath);
        }

        if (!string.IsNullOrWhiteSpace(connection.KeyPassword))
        {
            yield return ("key-pass", connection.KeyPassword);
        }

        if (connection.AllowUnencryptedKey)
        {
            yield return ("allow-unencrypted-key", "true");
        }

        foreach ((string key, string? value) in options)
        {
            yield return (key, value);
        }
    }
}
