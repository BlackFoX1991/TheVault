namespace TheVault.Services;

internal static class VaultAccessCoordinator
{
    // One lock per vault folder while anyone holds or waits for it. An entry is dropped when its last user
    // is done, so the temporary folders of restores and backup checks do not pile up for the process's life.
    private static readonly Dictionary<string, LockEntry> Locks = new(StringComparer.OrdinalIgnoreCase);

    private sealed class LockEntry(string vaultPath)
    {
        public AsyncReaderWriterLock Lock { get; } = new(Path.Combine(vaultPath, ".lock"));

        public int Users;
    }

    /// <summary>Whether <paramref name="vaultPath"/> has a lock entry, i.e. someone holds or waits for its lock (tests).</summary>
    internal static bool IsTracked(string vaultPath)
    {
        lock (Locks)
        {
            return Locks.ContainsKey(Path.GetFullPath(vaultPath));
        }
    }

    public static Task<IAsyncDisposable> AcquireReadAsync(string vaultPath, CancellationToken cancellationToken = default)
    {
        return AcquireAsync(vaultPath, write: false, cancellationToken);
    }

    public static Task<IAsyncDisposable> AcquireWriteAsync(string vaultPath, CancellationToken cancellationToken = default)
    {
        return AcquireAsync(vaultPath, write: true, cancellationToken);
    }

    private static async Task<IAsyncDisposable> AcquireAsync(string vaultPath, bool write, CancellationToken cancellationToken)
    {
        string normalizedPath = Path.GetFullPath(vaultPath);
        LockEntry entry;
        lock (Locks)
        {
            if (!Locks.TryGetValue(normalizedPath, out entry!))
            {
                entry = new LockEntry(normalizedPath);
                Locks[normalizedPath] = entry;
            }

            entry.Users++;
        }

        try
        {
            IAsyncDisposable held = write
                ? await entry.Lock.AcquireWriteAsync(cancellationToken)
                : await entry.Lock.AcquireReadAsync(cancellationToken);
            return new Lease(held, normalizedPath, entry);
        }
        catch
        {
            Return(normalizedPath, entry);
            throw;
        }
    }

    private static void Return(string normalizedPath, LockEntry entry)
    {
        lock (Locks)
        {
            if (--entry.Users == 0 && Locks.TryGetValue(normalizedPath, out LockEntry? current) && ReferenceEquals(current, entry))
            {
                Locks.Remove(normalizedPath);
            }
        }
    }

    private sealed class Lease(IAsyncDisposable held, string normalizedPath, LockEntry entry) : IAsyncDisposable
    {
        private int _disposed;

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            try
            {
                await held.DisposeAsync();
            }
            finally
            {
                Return(normalizedPath, entry);
            }
        }
    }

    /// <summary>
    /// Coordinates access to a single vault both in-process (multiple readers / single writer)
    /// and across processes. The in-process reader/writer gate ensures only one "resource owner"
    /// exists at any time (the first reader or the single writer). That owner additionally holds
    /// an OS-level exclusive lock on a per-vault lock file, so a second process (e.g. the GUI while
    /// the CLI runs) blocks instead of corrupting the shared index. Cross-process access is fully
    /// serialized (no shared cross-process reads); within a process readers still run concurrently.
    /// </summary>
    private sealed class AsyncReaderWriterLock
    {
        private const int FileLockRetryDelayMs = 50;

        // A sharing violation (IOException) is expected while another process holds the vault and is
        // retried indefinitely. UnauthorizedAccessException, by contrast, is usually a permanent
        // condition (filesystem ACLs, a read-only volume); bound the retries so a genuine permission
        // error surfaces as a failure instead of an infinite spin (~5s at the configured delay).
        private const int MaxUnauthorizedRetries = 100;

        // On Windows the lock is the open handle itself (FileShare.None), so deleting the file on close is
        // safe. On Unix FileShare.None is emulated with an advisory lock on the inode: unlinking on close
        // would let a waiter that already opened the old inode and a newcomer that creates a fresh file
        // both "hold" the lock. Keep the file there so every process locks the same inode.
        private static readonly FileOptions LockFileOptions = OperatingSystem.IsWindows() ? FileOptions.DeleteOnClose : FileOptions.None;

        private readonly SemaphoreSlim _entryGate = new(1, 1);
        private readonly SemaphoreSlim _resourceGate = new(1, 1);
        private readonly object _syncRoot = new();
        private readonly string _lockFilePath;
        private int _readerCount;
        private FileStream? _fileLock;

        public AsyncReaderWriterLock(string lockFilePath)
        {
            _lockFilePath = lockFilePath;
        }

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
                    try
                    {
                        await AcquireFileLockAsync(cancellationToken);
                    }
                    catch
                    {
                        _resourceGate.Release();
                        throw;
                    }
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

            try
            {
                await AcquireFileLockAsync(cancellationToken);
            }
            catch
            {
                _resourceGate.Release();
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
                ReleaseFileLock();
                _resourceGate.Release();
            }

            return ValueTask.CompletedTask;
        }

        private ValueTask ReleaseWriteAsync()
        {
            ReleaseFileLock();
            _resourceGate.Release();
            _entryGate.Release();
            return ValueTask.CompletedTask;
        }

        private async Task AcquireFileLockAsync(CancellationToken cancellationToken)
        {
            string? directory = Path.GetDirectoryName(_lockFilePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            int unauthorizedRetries = 0;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    _fileLock = new FileStream(_lockFilePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, LockFileOptions);
                    return;
                }
                catch (IOException)
                {
                    // Held by another process; back off and retry.
                    await Task.Delay(FileLockRetryDelayMs, cancellationToken);
                }
                catch (UnauthorizedAccessException) when (unauthorizedRetries++ < MaxUnauthorizedRetries)
                {
                    // Possibly a transient sharing/AV race; retry a bounded number of times. Once the
                    // budget is exhausted the exception propagates instead of spinning forever.
                    await Task.Delay(FileLockRetryDelayMs, cancellationToken);
                }
            }
        }

        private void ReleaseFileLock()
        {
            _fileLock?.Dispose();
            _fileLock = null;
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
