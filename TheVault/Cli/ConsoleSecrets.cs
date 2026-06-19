namespace TheVault.Cli;

/// <summary>
/// Reads secrets (passwords) from the terminal without echoing them, so they do not
/// end up in the shell history or on screen the way a <c>--pass</c> argument would.
/// Returns <c>null</c> when input is redirected (non-interactive / scripted use), so
/// callers can fall back to the explicit option and preserve scriptability.
/// </summary>
internal static class ConsoleSecrets
{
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
