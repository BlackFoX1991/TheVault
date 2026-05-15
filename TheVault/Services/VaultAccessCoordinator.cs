namespace TheVault.Services;

internal static class VaultAccessCoordinator
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, AsyncReaderWriterLock> Locks = new(StringComparer.OrdinalIgnoreCase);

    public static Task<IAsyncDisposable> AcquireReadAsync(string vaultPath, CancellationToken cancellationToken = default)
    {
        return GetLock(vaultPath).AcquireReadAsync(cancellationToken);
    }

    public static Task<IAsyncDisposable> AcquireWriteAsync(string vaultPath, CancellationToken cancellationToken = default)
    {
        return GetLock(vaultPath).AcquireWriteAsync(cancellationToken);
    }

    private static AsyncReaderWriterLock GetLock(string vaultPath)
    {
        string normalizedPath = Path.GetFullPath(vaultPath);
        return Locks.GetOrAdd(normalizedPath, static _ => new AsyncReaderWriterLock());
    }

    private sealed class AsyncReaderWriterLock
    {
        private readonly SemaphoreSlim _entryGate = new(1, 1);
        private readonly SemaphoreSlim _resourceGate = new(1, 1);
        private readonly object _syncRoot = new();
        private int _readerCount;

        public async Task<IAsyncDisposable> AcquireReadAsync(CancellationToken cancellationToken)
        {
            await _entryGate.WaitAsync(cancellationToken);

            bool firstReader;
            lock (_syncRoot)
            {
                firstReader = _readerCount == 0;
                _readerCount++;
            }

            try
            {
                if (firstReader)
                {
                    await _resourceGate.WaitAsync(cancellationToken);
                }
            }
            catch
            {
                lock (_syncRoot)
                {
                    _readerCount--;
                }

                _entryGate.Release();
                throw;
            }

            _entryGate.Release();
            return new Releaser(this, isWriteLock: false);
        }

        public async Task<IAsyncDisposable> AcquireWriteAsync(CancellationToken cancellationToken)
        {
            await _entryGate.WaitAsync(cancellationToken);
            try
            {
                await _resourceGate.WaitAsync(cancellationToken);
            }
            catch
            {
                _entryGate.Release();
                throw;
            }

            return new Releaser(this, isWriteLock: true);
        }

        private ValueTask ReleaseReadAsync()
        {
            bool lastReader;
            lock (_syncRoot)
            {
                _readerCount--;
                lastReader = _readerCount == 0;
            }

            if (lastReader)
            {
                _resourceGate.Release();
            }

            return ValueTask.CompletedTask;
        }

        private ValueTask ReleaseWriteAsync()
        {
            _resourceGate.Release();
            _entryGate.Release();
            return ValueTask.CompletedTask;
        }

        private sealed class Releaser : IAsyncDisposable
        {
            private readonly AsyncReaderWriterLock _owner;
            private readonly bool _isWriteLock;
            private int _disposed;

            public Releaser(AsyncReaderWriterLock owner, bool isWriteLock)
            {
                _owner = owner;
                _isWriteLock = isWriteLock;
            }

            public ValueTask DisposeAsync()
            {
                if (Interlocked.Exchange(ref _disposed, 1) != 0)
                {
                    return ValueTask.CompletedTask;
                }

                return _isWriteLock
                    ? _owner.ReleaseWriteAsync()
                    : _owner.ReleaseReadAsync();
            }
        }
    }
}
