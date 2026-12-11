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
    private static readonly AsyncLocal<WarningCollector?> CurrentWarnings = new();

    public static void Write(string message)
    {
        Action<string> sink = CurrentSink.Value ?? Console.WriteLine;
        sink(message);
    }

    /// <summary>
    /// Raised for every <see cref="Warn"/>, process-wide and on the calling thread, so a GUI can surface
    /// security-relevant warnings that would otherwise only end up in a captured message list. The
    /// argument is the warning text without the "WARNING: " prefix. Handlers must not block or throw;
    /// a throwing handler is ignored.
    /// </summary>
    public static event Action<string>? WarningRaised;

    /// <summary>Writes "WARNING: <paramref name="message"/>" to the current sink and raises <see cref="WarningRaised"/>.</summary>
    public static void Warn(string message)
    {
        Write("WARNING: " + message);
        CurrentWarnings.Value?.Add(message);
        Action<string>? handlers = WarningRaised;
        if (handlers is null)
        {
            return;
        }

        foreach (Action<string> handler in handlers.GetInvocationList().Cast<Action<string>>())
        {
            try
            {
                handler(message);
            }
            catch (Exception)
            {
                // A broken listener must not fail the vault operation that raised the warning.
            }
        }
    }

    public static IDisposable Redirect(Action<string> sink)
    {
        ArgumentNullException.ThrowIfNull(sink);
        Action<string>? previous = CurrentSink.Value;
        CurrentSink.Value = sink;
        return new SinkScope(previous);
    }

    /// <summary>
    /// Collects the text of every <see cref="Warn"/> of this logical operation (child tasks included)
    /// until disposed, so a structured result can carry its warnings. Nested collectors also forward
    /// to the outer one.
    /// </summary>
    internal static WarningCollector CollectWarnings()
    {
        WarningCollector collector = new(CurrentWarnings.Value);
        CurrentWarnings.Value = collector;
        return collector;
    }

    internal sealed class WarningCollector : IDisposable
    {
        private readonly WarningCollector? _outer;
        private readonly List<string> _items = new();
        private int _disposed;

        public WarningCollector(WarningCollector? outer)
        {
            _outer = outer;
        }

        public void Add(string message)
        {
            lock (_items)
            {
                _items.Add(message);
            }

            _outer?.Add(message);
        }

        public IReadOnlyList<string> ToList()
        {
            lock (_items)
            {
                return _items.ToArray();
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                CurrentWarnings.Value = _outer;
            }
        }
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
