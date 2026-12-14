namespace TheVault.Services;

/// <summary>
/// Append-only, encrypted audit log stored outside the node index so that the (unbounded)
/// operation history no longer bloats the index and is no longer re-verified on every load. Each
/// line is an independent AEAD record (JSONL); appending a record is O(1). Each
/// <see cref="JournalEntry"/> additionally carries its own signature, verified on demand by the
/// <c>verify</c> command.
///
/// <para>Shadow-layout vaults record the committed byte length of the journal in the metadata. Bytes
/// past it belong to an operation that never committed (crash between append and metadata write) and
/// are ignored on read and cut off before the next append; a file shorter than it was truncated.</para>
/// </summary>
internal static class VaultJournalStore
{
    /// <summary>Journal file of every vault before its first password rotation in layout 2.</summary>
    public const string DefaultJournalFile = "journal/journal.log";

    /// <summary>Where a vault's journal lives: the file (relative to the vault, '/' separated) and, in
    /// the shadow layout, its committed length in bytes (<c>null</c> = untracked legacy journal).</summary>
    public readonly record struct Location(string RelativeFile, long? CommittedLength);

    public static string GetJournalKeyInfo(string vaultId) => "TheVault.JournalKey:v1:" + vaultId;

    private static byte[] BuildAad(string vaultId) => Encoding.UTF8.GetBytes("TheVault.Journal:" + vaultId);

    /// <summary>Only the default name and rotation-generated names are accepted, so an authenticated
    /// but unexpected value can never point the journal outside the vault's journal folder.</summary>
    internal static bool IsValidJournalFileName(string relativeFile)
    {
        if (relativeFile == DefaultJournalFile)
        {
            return true;
        }

        const string prefix = "journal/journal-";
        return relativeFile.Length == prefix.Length + 32 + 4
            && relativeFile.StartsWith(prefix, StringComparison.Ordinal)
            && relativeFile.EndsWith(".log", StringComparison.Ordinal)
            && relativeFile.AsSpan(prefix.Length, 32).ToString().All(char.IsAsciiHexDigitLower);
    }

    internal static string GetLogPath(string vaultPath, string relativeFile)
    {
        if (!IsValidJournalFileName(relativeFile))
        {
            throw new InvalidDataException("Invalid journal file name in the vault metadata: " + relativeFile);
        }

        return Path.Combine(vaultPath, "journal", relativeFile["journal/".Length..]);
    }

    /// <summary>A fresh journal file name for a rewrite (password rotation).</summary>
    public static string NewJournalFileName() => "journal/journal-" + Guid.NewGuid().ToString("N") + ".log";

    /// <summary>
    /// Appends <paramref name="entries"/> and returns the new committed-length candidate (the file length
    /// after the append). The caller records it in the metadata, which is what commits the records.
    /// </summary>
    public static async Task<long> AppendAsync(string vaultPath, Location location, byte[] journalKey, string vaultId, IReadOnlyList<JournalEntry> entries, CancellationToken cancellationToken)
    {
        string logPath = GetLogPath(vaultPath, location.RelativeFile);
        Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
        byte[] aad = BuildAad(vaultId);

        StringBuilder builder = new StringBuilder();
        foreach (JournalEntry entry in entries)
        {
            byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(entry, JsonOptions.Compact);
            EncryptedPacket packet = CryptoService.EncryptJsonPacket(journalKey, plaintext, aad);
            builder.Append(JsonSerializer.Serialize(packet, JsonOptions.Compact));
            builder.Append('\n');
        }

        await using FileStream stream = new FileStream(logPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1024 * 64, FileOptions.Asynchronous);
        long validLength;
        if (location.CommittedLength is long committed)
        {
            if (stream.Length < committed)
            {
                throw new InvalidDataException(
                    $"Vault journal was truncated: the metadata records {committed} committed bytes but the file has {stream.Length}.");
            }

            if (stream.Length > committed)
            {
                VaultOutput.Warn("Discarded the journal records of an operation that never committed (an earlier write was interrupted).");
            }

            validLength = committed;
        }
        else
        {
            // Legacy journal: a crash mid-append can leave a torn record without its newline. It was
            // never committed (the metadata anchor is written after the append); cut it off so the next
            // record is not glued onto it.
            validLength = await FindCompleteRecordsLengthAsync(stream, cancellationToken);
        }

        if (validLength != stream.Length)
        {
            stream.SetLength(validLength);
        }

        stream.Seek(validLength, SeekOrigin.Begin);
        byte[] bytes = Encoding.UTF8.GetBytes(builder.ToString());
        await stream.WriteAsync(bytes, cancellationToken);
        await stream.FlushAsync(cancellationToken);
        // The metadata (journal anchor) is written after this append; make the journal durable first so
        // a power loss cannot persist the anchor without the entries it covers.
        stream.Flush(flushToDisk: true);
        return stream.Length;
    }

    /// <summary>Length of the complete (newline-terminated) records of a legacy journal; used once when a
    /// vault moves to the shadow layout.</summary>
    public static async Task<long> GetCompleteLengthAsync(string vaultPath, string relativeFile, CancellationToken cancellationToken)
    {
        string logPath = GetLogPath(vaultPath, relativeFile);
        if (!File.Exists(logPath))
        {
            return 0;
        }

        await using FileStream stream = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
        return await FindCompleteRecordsLengthAsync(stream, cancellationToken);
    }

    /// <summary>
    /// Returns the length of the prefix that ends with the last newline (0 when the file has none), i.e.
    /// the bytes that belong to complete records. Scans backwards from the end, so the cost is bounded by
    /// the size of the torn tail rather than the size of the journal.
    /// </summary>
    internal static async Task<long> FindCompleteRecordsLengthAsync(FileStream stream, CancellationToken cancellationToken)
    {
        return await FindLineStartBeforeAsync(stream, stream.Length, cancellationToken);
    }

    /// <summary>Position just after the last '\n' strictly before <paramref name="end"/> (0 if none).</summary>
    private static async Task<long> FindLineStartBeforeAsync(FileStream stream, long end, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[4096];
        long position = end;
        while (position > 0)
        {
            int count = (int)Math.Min(buffer.Length, position);
            position -= count;
            stream.Seek(position, SeekOrigin.Begin);
            await ReadExactlyAsync(stream, buffer.AsMemory(0, count), cancellationToken);
            int newline = Array.LastIndexOf(buffer, (byte)'\n', count - 1, count);
            if (newline >= 0)
            {
                return position + newline + 1;
            }
        }

        return 0;
    }

    /// <summary>
    /// Decodes the last committed record (the one ending at <paramref name="location"/>'s committed
    /// length) without reading the rest of the journal. <c>null</c> for an empty journal.
    /// </summary>
    public static async Task<JournalEntry?> ReadLastCommittedAsync(string vaultPath, Location location, byte[] journalKey, string vaultId, CancellationToken cancellationToken)
    {
        long committed = location.CommittedLength ?? throw new InvalidOperationException("The journal has no committed length.");
        if (committed == 0)
        {
            return null;
        }

        string logPath = GetLogPath(vaultPath, location.RelativeFile);
        if (!File.Exists(logPath))
        {
            throw new InvalidDataException("Vault journal file is missing.");
        }

        await using FileStream stream = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
        if (stream.Length < committed)
        {
            throw new InvalidDataException(
                $"Vault journal was truncated: the metadata records {committed} committed bytes but the file has {stream.Length}.");
        }

        byte[] last = new byte[1];
        stream.Seek(committed - 1, SeekOrigin.Begin);
        await ReadExactlyAsync(stream, last, cancellationToken);
        if (last[0] != (byte)'\n')
        {
            throw new InvalidDataException("Vault journal does not end with a complete record at its committed length.");
        }

        long start = await FindLineStartBeforeAsync(stream, committed - 1, cancellationToken);
        byte[] line = new byte[committed - 1 - start];
        stream.Seek(start, SeekOrigin.Begin);
        await ReadExactlyAsync(stream, line, cancellationToken);
        return TryDecodeEntry(Encoding.UTF8.GetString(line), journalKey, BuildAad(vaultId))
            ?? throw new InvalidDataException("The last committed journal record is corrupt or tampered.");
    }

    /// <summary>
    /// Reads the journal. With a committed length only those bytes are read and every record in them
    /// must decode; bytes beyond belong to an uncommitted operation and are ignored. Without one (legacy)
    /// a torn trailing record is tolerated.
    /// </summary>
    public static async Task<List<JournalEntry>> ReadAllAsync(string vaultPath, Location location, byte[] journalKey, string vaultId, bool strict, CancellationToken cancellationToken)
    {
        List<JournalEntry> entries = new List<JournalEntry>();
        string logPath = GetLogPath(vaultPath, location.RelativeFile);
        if (!File.Exists(logPath))
        {
            if (location.CommittedLength is > 0 && strict)
            {
                throw new InvalidDataException("Vault journal file is missing.");
            }

            return entries;
        }

        string text;
        if (location.CommittedLength is long committed)
        {
            await using FileStream stream = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 64, FileOptions.Asynchronous);
            if (stream.Length < committed && strict)
            {
                throw new InvalidDataException(
                    $"Vault journal was truncated: the metadata records {committed} committed bytes but the file has {stream.Length}.");
            }

            byte[] bytes = new byte[Math.Min(committed, stream.Length)];
            await ReadExactlyAsync(stream, bytes, cancellationToken);
            text = Encoding.UTF8.GetString(bytes);
        }
        else
        {
            text = await File.ReadAllTextAsync(logPath, Encoding.UTF8, cancellationToken);
        }

        bool tolerateTornTail = location.CommittedLength is null;
        byte[] aad = BuildAad(vaultId);
        string[] lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            JournalEntry? entry = TryDecodeEntry(line, journalKey, aad);
            if (entry is null)
            {
                if (tolerateTornTail && IsLastNonEmptyLine(lines, i))
                {
                    break; // torn trailing record from an interrupted append
                }

                if (strict)
                {
                    throw new InvalidDataException($"Vault journal is corrupt or tampered at record {i + 1}.");
                }

                continue;
            }

            entries.Add(entry);
        }

        return entries;
    }

    /// <summary>
    /// Reads the committed records between byte <paramref name="start"/> (a record boundary, e.g. an earlier
    /// committed length) and <paramref name="end"/> (the committed length). Every record must decode.
    /// </summary>
    public static async Task<List<JournalEntry>> ReadRangeAsync(string vaultPath, string relativeFile, long start, long end, byte[] journalKey, string vaultId,
        CancellationToken cancellationToken)
    {
        if (start < 0 || end < start)
        {
            throw new ArgumentOutOfRangeException(nameof(start));
        }

        var entries = new List<JournalEntry>();
        if (end == start)
        {
            return entries;
        }

        await using FileStream stream = new FileStream(GetLogPath(vaultPath, relativeFile), FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 64, FileOptions.Asynchronous);
        if (stream.Length < end)
        {
            throw new InvalidDataException($"Vault journal was truncated: the metadata records {end} committed bytes but the file has {stream.Length}.");
        }

        stream.Position = start;
        byte[] bytes = new byte[end - start];
        await ReadExactlyAsync(stream, bytes, cancellationToken);
        byte[] aad = BuildAad(vaultId);
        string[] lines = Encoding.UTF8.GetString(bytes).Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            entries.Add(TryDecodeEntry(line, journalKey, aad) ?? throw new InvalidDataException("Vault journal is corrupt or tampered."));
        }

        return entries;
    }

    public static async Task<int> CountAsync(string vaultPath, Location location, byte[] journalKey, string vaultId, CancellationToken cancellationToken)
    {
        return (await ReadAllAsync(vaultPath, location, journalKey, vaultId, strict: false, cancellationToken)).Count;
    }

    /// <summary>
    /// Encrypts <paramref name="entries"/> under <paramref name="journalKey"/> into a NEW journal file
    /// (durably) and returns its name and length. The current file is left untouched, so until the
    /// metadata names the new file the old journal stays authoritative (password rotation).
    /// </summary>
    public static async Task<(string RelativeFile, long Length)> WriteNewFileAsync(string vaultPath, byte[] journalKey, string vaultId,
        IReadOnlyList<JournalEntry> entries, CancellationToken cancellationToken)
    {
        byte[] aad = BuildAad(vaultId);
        StringBuilder builder = new StringBuilder();
        foreach (JournalEntry entry in entries)
        {
            byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(entry, JsonOptions.Compact);
            EncryptedPacket packet = CryptoService.EncryptJsonPacket(journalKey, plaintext, aad);
            builder.Append(JsonSerializer.Serialize(packet, JsonOptions.Compact));
            builder.Append('\n');
        }

        string relativeFile = NewJournalFileName();
        byte[] bytes = Encoding.UTF8.GetBytes(builder.ToString());
        await AtomicFile.WriteAsync(GetLogPath(vaultPath, relativeFile), stream => stream.WriteAsync(bytes, cancellationToken).AsTask(), cancellationToken);
        return (relativeFile, bytes.LongLength);
    }

    private static async Task ReadExactlyAsync(Stream stream, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        int read = 0;
        while (read < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer[read..], cancellationToken);
            if (n == 0)
            {
                throw new EndOfStreamException("Unexpected end of journal file.");
            }

            read += n;
        }
    }

    private static bool IsLastNonEmptyLine(string[] lines, int index)
    {
        for (int j = index + 1; j < lines.Length; j++)
        {
            if (!string.IsNullOrWhiteSpace(lines[j]))
            {
                return false;
            }
        }

        return true;
    }

    private static JournalEntry? TryDecodeEntry(string line, byte[] journalKey, byte[] aad)
    {
        try
        {
            EncryptedPacket? packet = JsonSerializer.Deserialize<EncryptedPacket>(line, JsonOptions.Compact);
            if (packet is null)
            {
                return null;
            }

            byte[] plaintext = CryptoService.DecryptPacket(journalKey, packet, aad);
            return JsonSerializer.Deserialize<JournalEntry>(plaintext, JsonOptions.Compact);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or CryptographicException or ArgumentException)
        {
            return null;
        }
    }
}
