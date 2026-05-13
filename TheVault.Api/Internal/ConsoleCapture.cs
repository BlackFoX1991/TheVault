namespace TheVault.Api.Internal;

internal static class ConsoleCapture
{
    private static readonly object SyncRoot = new object();

    public static IReadOnlyList<string> Capture(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        return Capture(() =>
        {
            action();
            return true;
        }).Messages;
    }

    public static (T Result, IReadOnlyList<string> Messages) Capture<T>(Func<T> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        lock (SyncRoot)
        {
            TextWriter originalOut = Console.Out;
            TextWriter originalError = Console.Error;
            using StringWriter outWriter = new StringWriter();
            using StringWriter errorWriter = new StringWriter();

            try
            {
                Console.SetOut(outWriter);
                Console.SetError(errorWriter);
                T result = action();
                return (result, CollectMessages(outWriter, errorWriter));
            }
            finally
            {
                Console.SetOut(originalOut);
                Console.SetError(originalError);
            }
        }
    }

    private static IReadOnlyList<string> CollectMessages(StringWriter outWriter, StringWriter errorWriter)
    {
        List<string> messages = new List<string>();
        AppendLines(messages, outWriter.ToString());
        AppendLines(messages, errorWriter.ToString());
        return messages;
    }

    private static void AppendLines(List<string> messages, string rawText)
    {
        using StringReader reader = new StringReader(rawText);
        while (reader.ReadLine() is string line)
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                messages.Add(line);
            }
        }
    }
}
