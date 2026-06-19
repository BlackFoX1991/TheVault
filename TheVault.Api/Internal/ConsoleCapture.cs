using TheVault.Services;

namespace TheVault.Api.Internal;

/// <summary>
/// Collects the status messages a <see cref="VaultService"/> call emits by redirecting the
/// ambient <see cref="VaultOutput"/> sink for the duration of the call. Unlike the previous
/// implementation it does not swap the process-wide <see cref="Console.Out"/>, so concurrent
/// API calls no longer interfere and no global lock is required. The collector is thread-safe
/// because some operations (e.g. batch export) emit messages from parallel tasks.
/// </summary>
internal static class ConsoleCapture
{
    public static IReadOnlyList<string> Capture(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        MessageCollector collector = new MessageCollector();
        using (VaultOutput.Redirect(collector.Add))
        {
            action();
        }

        return collector.ToList();
    }

    public static (T Result, IReadOnlyList<string> Messages) Capture<T>(Func<T> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        MessageCollector collector = new MessageCollector();
        T result;
        using (VaultOutput.Redirect(collector.Add))
        {
            result = action();
        }

        return (result, collector.ToList());
    }

    public static async Task<IReadOnlyList<string>> CaptureAsync(Func<Task> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        MessageCollector collector = new MessageCollector();
        using (VaultOutput.Redirect(collector.Add))
        {
            await action();
        }

        return collector.ToList();
    }

    public static async Task<(T Result, IReadOnlyList<string> Messages)> CaptureAsync<T>(Func<Task<T>> action)
    {
        ArgumentNullException.ThrowIfNull(action);

        MessageCollector collector = new MessageCollector();
        T result;
        using (VaultOutput.Redirect(collector.Add))
        {
            result = await action();
        }

        return (result, collector.ToList());
    }

    private sealed class MessageCollector
    {
        private readonly List<string> _messages = new List<string>();
        private readonly object _gate = new object();

        public void Add(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                return;
            }

            lock (_gate)
            {
                using StringReader reader = new StringReader(message);
                while (reader.ReadLine() is string line)
                {
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        _messages.Add(line);
                    }
                }
            }
        }

        public IReadOnlyList<string> ToList()
        {
            lock (_gate)
            {
                return _messages.ToArray();
            }
        }
    }
}
