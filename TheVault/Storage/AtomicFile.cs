namespace TheVault.Services;

/// <summary>
/// Helpers that write a file by first writing to a unique temporary file in the
/// same directory and then performing an atomic rename over the target. This
/// prevents a crash or power loss mid-write from leaving a truncated/corrupt
/// file behind - which for the vault index or metadata would mean total data loss.
/// </summary>
internal static class AtomicFile
{
    public static void WriteAllText(string path, string contents, Encoding encoding)
    {
        EnsureDirectory(path);
        string tempPath = GetTempPath(path);
        try
        {
            File.WriteAllText(tempPath, contents, encoding);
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
            await File.WriteAllTextAsync(tempPath, contents, encoding, cancellationToken);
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
        int bufferSize = 4096)
    {
        EnsureDirectory(path);
        string tempPath = GetTempPath(path);
        try
        {
            await using (FileStream stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize, FileOptions.Asynchronous))
            {
                await writeAsync(stream);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(tempPath, path, overwrite: true);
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
