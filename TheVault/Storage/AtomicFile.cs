namespace TheVault.Services;

/// <summary>
/// Helpers that write a file by first writing to a unique temporary file in the
/// same directory and then performing an atomic rename over the target. This
/// prevents a crash or power loss mid-write from leaving a truncated/corrupt
/// file behind - which for the vault index or metadata would mean total data loss.
///
/// <para>By default, the temporary file's contents are flushed all the way to the physical medium
/// (<see cref="FileStream.Flush(bool)"/> with <c>flushToDisk: true</c>) <em>before</em> the rename, so a
/// power loss cannot leave the renamed target pointing at data still sitting in the OS write cache.
/// Note the directory entry created by the rename is not separately fsync'd (.NET exposes no portable
/// way to do so); on the journaled filesystems this runs on the rename itself is atomic/recoverable.</para>
/// </summary>
internal static class AtomicFile
{
    public static void WriteAllText(string path, string contents, Encoding encoding)
    {
        EnsureDirectory(path);
        string tempPath = GetTempPath(path);
        try
        {
            using (FileStream stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                using (StreamWriter writer = new StreamWriter(stream, encoding, leaveOpen: true))
                {
                    writer.Write(contents);
                }

                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, path, overwrite: true);
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    public static async Task WriteAllTextAsync(string path, string contents, Encoding encoding, CancellationToken cancellationToken)
    {
        EnsureDirectory(path);
        string tempPath = GetTempPath(path);
        try
        {
            await using (FileStream stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
            {
                await using (StreamWriter writer = new StreamWriter(stream, encoding, leaveOpen: true))
                {
                    await writer.WriteAsync(contents.AsMemory(), cancellationToken);
                }

                // No async fsync exists in .NET; the synchronous flush-to-disk is the durability barrier.
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, path, overwrite: true);
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    /// <summary>
    /// Opens a temporary destination stream, lets the caller write to it, flushes
    /// it and then atomically renames it over the target path.
    /// </summary>
    public static async Task WriteAsync(
        string path,
        Func<FileStream, Task> writeAsync,
        CancellationToken cancellationToken,
        int bufferSize = 4096,
        bool flushToDisk = true)
    {
        EnsureDirectory(path);
        string tempPath = GetTempPath(path);
        try
        {
            await using (FileStream stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize, FileOptions.Asynchronous))
            {
                await writeAsync(stream);
                await stream.FlushAsync(cancellationToken);
                if (flushToDisk)
                {
                    // Vault state and objects must be durable before the rename makes them visible.
                    stream.Flush(flushToDisk: true);
                }
            }

            File.Move(tempPath, path, overwrite: true);
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    /// <summary>
    /// Copies <paramref name="sourcePath"/> over <paramref name="destinationPath"/> atomically and durably:
    /// the bytes are written to a temp file, flushed to the physical medium, then renamed over the target.
    /// Unlike <see cref="File.Copy(string,string,bool)"/>, a power loss can neither leave a half-written
    /// target nor a target whose data never reached the disk.
    /// </summary>
    public static void CopyDurable(string sourcePath, string destinationPath)
    {
        EnsureDirectory(destinationPath);
        string tempPath = GetTempPath(destinationPath);
        try
        {
            using (FileStream source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (FileStream destination = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                source.CopyTo(destination);
                destination.Flush(flushToDisk: true);
            }

            File.Move(tempPath, destinationPath, overwrite: true);
        }
        catch
        {
            TryDelete(tempPath);
            throw;
        }
    }

    private static string GetTempPath(string path)
    {
        return path + ".tmp-" + Guid.NewGuid().ToString("N");
    }

    private static void EnsureDirectory(string path)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Best-effort cleanup of the temp file; ignore secondary failures.
        }
    }
}
