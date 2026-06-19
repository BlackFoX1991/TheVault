namespace TheVault.Services;

/// <summary>
/// Ambient status-message sink for <see cref="VaultService"/>. The CLI leaves it at its
/// default (writes to the console); the API redirects it per call to collect messages,
/// instead of globally swapping <see cref="Console.Out"/> (which was neither thread-safe
/// nor concurrency-friendly). Backed by <see cref="AsyncLocal{T}"/> so the redirection
/// flows across <c>await</c> boundaries and stays isolated per logical operation.
/// </summary>
public static class VaultOutput
{
    private static readonly AsyncLocal<Action<string>?> CurrentSink = new();

    public static void Write(string message)
    {
        Action<string> sink = CurrentSink.Value ?? Console.WriteLine;
        sink(message);
    }

    public static IDisposable Redirect(Action<string> sink)
    {
        ArgumentNullException.ThrowIfNull(sink);
        Action<string>? previous = CurrentSink.Value;
        CurrentSink.Value = sink;
        return new SinkScope(previous);
    }

    private sealed class SinkScope : IDisposable
    {
        private readonly Action<string>? _previous;
        private int _disposed;

        public SinkScope(Action<string>? previous)
        {
            _previous = previous;
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                CurrentSink.Value = _previous;
            }
        }
    }
}
