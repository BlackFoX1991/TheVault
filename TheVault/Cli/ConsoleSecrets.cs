namespace TheVault.Cli;

/// <summary>
/// Reads secrets (passwords) from the terminal without echoing them, so they do not
/// end up in the shell history or on screen the way a <c>--pass</c> argument would.
/// Returns <c>null</c> when input is redirected (non-interactive / scripted use), so
/// callers can fall back to the explicit option and preserve scriptability.
/// </summary>
internal static class ConsoleSecrets
{
    /// <summary>
    /// Prompts for a NEW secret twice (entry + confirmation) without echoing. Returns the secret only
    /// when both entries match; otherwise reports the mismatch and returns <c>null</c> so the caller can
    /// fall back to the explicit option. Returns <c>null</c> under redirected input (scripted use).
    /// </summary>
    public static string? PromptHiddenConfirmed(string prompt, string confirmPrompt)
    {
        string? first = PromptHidden(prompt);
        if (string.IsNullOrEmpty(first))
        {
            return null;
        }

        string? second = PromptHidden(confirmPrompt);
        if (!string.Equals(first, second, StringComparison.Ordinal))
        {
            Console.Error.WriteLine("Passwords did not match.");
            return null;
        }

        return first;
    }

    public static string? PromptHidden(string prompt)
    {
        if (Console.IsInputRedirected)
        {
            return null;
        }

        Console.Write(prompt);
        StringBuilder builder = new StringBuilder();
        while (true)
        {
            ConsoleKeyInfo key = Console.ReadKey(intercept: true);
            switch (key.Key)
            {
                case ConsoleKey.Enter:
                    Console.WriteLine();
                    return builder.ToString();
                case ConsoleKey.Escape:
                    Console.WriteLine();
                    return null;
                case ConsoleKey.Backspace:
                    if (builder.Length > 0)
                    {
                        builder.Length--;
                    }

                    break;
                default:
                    if (!char.IsControl(key.KeyChar))
                    {
                        builder.Append(key.KeyChar);
                    }

                    break;
            }
        }
    }
}
