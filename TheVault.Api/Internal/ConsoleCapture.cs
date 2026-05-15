namespace TheVault.Api.Internal;

internal static class ConsoleCapture
{
    private static readonly SemaphoreSlim SyncRoot = new SemaphoreSlim(1, 1);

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

        SyncRoot.Wait();
        try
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
        finally
        {
            SyncRoot.Release();
        }
    }

    public static async Task<IReadOnlyList<string>> CaptureAsync(Func<Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        (bool _, IReadOnlyList<string> messages) = await CaptureAsync(async () =>
        {
            await action();
            return true;
        });

        return messages;
    }

    public static async Task<(T Result, IReadOnlyList<string> Messages)> CaptureAsync<T>(Func<Task<T>> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        await SyncRoot.WaitAsync();
        try
        {
            TextWriter originalOut = Console.Out;
            TextWriter originalError = Console.Error;
            using StringWriter outWriter = new StringWriter();
            using StringWriter errorWriter = new StringWriter();

            try
            {
                Console.SetOut(outWriter);
                Console.SetError(errorWriter);
                T result = await action();
                return (result, CollectMessages(outWriter, errorWriter));
            }
            finally
            {
                Console.SetOut(originalOut);
                Console.SetError(originalError);
            }
        }
        finally
        {
            SyncRoot.Release();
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
