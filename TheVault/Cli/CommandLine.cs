namespace TheVault.Cli;

public sealed class CommandLine
{
    public string? Command { get; private set; }

    public Dictionary<string, string> Options { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public static CommandLine Parse(string[] args)
    {
        CommandLine commandLine = new CommandLine();
        int num = 0;
        if (args.Length == 0)
        {
            return commandLine;
        }
        if (args[0] == "-p")
        {
            if (args.Length < 2)
            {
                throw new ArgumentException("Missing command after -p.");
            }
            commandLine.Command = args[1].Trim().ToLowerInvariant();
            num = 2;
        }
        else if (!args[0].StartsWith('-'))
        {
            commandLine.Command = args[0].Trim().ToLowerInvariant();
            num = 1;
        }
        else
        {
            commandLine.Command = null;
            num = 0;
        }
        for (int i = num; i < args.Length; i++)
        {
            string text = args[i];
            if (!text.StartsWith("--", StringComparison.Ordinal))
            {
                throw new ArgumentException("Unexpected argument: " + text);
            }
            string text2 = text;
            string text3 = text2.Substring(2, text2.Length - 2).Trim();
            if (text3.Length == 0)
            {
                throw new ArgumentException("Empty option name.");
            }
            string value = "true";
            if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                value = args[i + 1];
                i++;
            }
            commandLine.Options[text3] = value;
        }
        return commandLine;
    }

    public static CommandLine From(string command, IDictionary<string, string> options)
    {
        CommandLine commandLine = new CommandLine
        {
            Command = command.Trim().ToLowerInvariant()
        };
        foreach (KeyValuePair<string, string> option in options)
        {
            commandLine.Options[option.Key] = option.Value;
        }
        return commandLine;
    }

    public string Need(string key)
    {
        if (!Options.TryGetValue(key, out string? value) || string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Missing required option --" + key + ".");
        }
        return value;
    }

    [return: NotNullIfNotNull(nameof(fallback))]
    public string? Get(string key, string? fallback = null)
    {
        if (!Options.TryGetValue(key, out string? value) || string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }
        return value;
    }

    public bool Has(string key)
    {
        return Options.ContainsKey(key);
    }

    /// <summary>
    /// Evaluates a boolean flag. Unlike <see cref="Has"/> (which only checks presence), an explicit
    /// falsey value is honoured, so <c>--force false</c> / <c>--compress 0</c> / <c>--repair off</c> do
    /// NOT enable the flag. A bare <c>--flag</c> (no value) counts as true.
    /// </summary>
    public bool Flag(string key)
    {
        if (!Options.TryGetValue(key, out string? value))
        {
            return false;
        }

        string normalized = (value ?? string.Empty).Trim();
        if (normalized.Length == 0)
        {
            return true;
        }

        return !(string.Equals(normalized, "false", StringComparison.OrdinalIgnoreCase)
            || normalized == "0"
            || string.Equals(normalized, "no", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "off", StringComparison.OrdinalIgnoreCase));
    }
}
