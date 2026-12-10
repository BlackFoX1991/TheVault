namespace TheVault.Services;

/// <summary>
/// Append-only, encrypted audit log stored outside the node index so that the (unbounded)
/// operation history no longer bloats <c>index.enc</c> and is no longer re-verified on every
/// load. Each line is an independent AES-GCM record (JSONL); appending a record is O(1) and a
/// torn trailing line from a crash is tolerated. Each <see cref="JournalEntry"/> additionally
/// carries its own RSA-PSS signature, verified on demand by the <c>verify</c> command.
/// </summary>
internal static class VaultJournalStore
{
    private const string JournalFileName = "journal.log";

    public static string GetJournalKeyInfo(string vaultId) => "TheVault.JournalKey:v1:" + vaultId;

    private static string GetLogPath(string vaultPath) => Path.Combine(vaultPath, "journal", JournalFileName);

    private static byte[] BuildAad(string vaultId) => Encoding.UTF8.GetBytes("TheVault.Journal:" + vaultId);

    public static async Task AppendAsync(string vaultPath, byte[] journalKey, string vaultId, IReadOnlyList<JournalEntry> entries, CancellationToken cancellationToken)
    {
        if (entries.Count == 0)
        {
            return;
        }

        string logPath = GetLogPath(vaultPath);
        Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
        byte[] aad = BuildAad(vaultId);

        StringBuilder builder = new StringBuilder();
        foreach (JournalEntry entry in entries)
        {
            byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(entry, JsonOptions.Compact);
            EncryptedPacket packet = CryptoService.EncryptPacket(journalKey, plaintext, aad);
            builder.Append(JsonSerializer.Serialize(packet, JsonOptions.Compact));
            builder.Append('\n');
        }

        await using FileStream stream = new FileStream(logPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1024 * 64, FileOptions.Asynchronous);
        // A crash mid-append can leave a torn record without its terminating newline. Such a record was
        // never committed (the metadata anchor is written after the append), so cut it off before
        // appending; otherwise the next record would be glued onto the torn bytes and the whole line
        // would become undecodable, permanently breaking the chain.
        long validLength = await FindCompleteRecordsLengthAsync(stream, cancellationToken);
        if (validLength != stream.Length)
        {
            stream.SetLength(validLength);
        }

        stream.Seek(validLength, SeekOrigin.Begin);
        byte[] bytes = Encoding.UTF8.GetBytes(builder.ToString());
        await stream.WriteAsync(bytes, cancellationToken);
        await stream.FlushAsync(cancellationToken);
        // The metadata (journal anchor) is written after this append with a durable flush; make the
        // journal durable first so a power loss cannot persist the anchor without the entries it covers.
        stream.Flush(flushToDisk: true);
    }

    /// <summary>
    /// Returns the length of the prefix that ends with the last newline (0 when the file has none), i.e.
    /// the bytes that belong to complete records. Scans backwards from the end, so the cost is bounded by
    /// the size of the torn tail rather than the size of the journal.
    /// </summary>
    internal static async Task<long> FindCompleteRecordsLengthAsync(FileStream stream, CancellationToken cancellationToken)
    {
        long length = stream.Length;
        if (length == 0)
        {
            return 0;
        }

        byte[] buffer = new byte[4096];
        long position = length;
        while (position > 0)
        {
            int count = (int)Math.Min(buffer.Length, position);
            position -= count;
            stream.Seek(position, SeekOrigin.Begin);
            int read = 0;
            while (read < count)
            {
                int n = await stream.ReadAsync(buffer.AsMemory(read, count - read), cancellationToken);
                if (n == 0)
                {
                    throw new EndOfStreamException("Unexpected end of journal file.");
                }

                read += n;
            }

            int newline = Array.LastIndexOf(buffer, (byte)'\n', count - 1, count);
            if (newline >= 0)
            {
                return position + newline + 1;
            }
        }

        return 0;
    }

    /// <summary>
    /// Reads all journal records. A failed final line is treated as a torn write and ignored.
    /// A failed non-final line (or a GCM authentication failure) indicates tampering and throws
    /// when <paramref name="strict"/> is true.
    /// </summary>
    public static async Task<List<JournalEntry>> ReadAllAsync(string vaultPath, byte[] journalKey, string vaultId, bool strict, CancellationToken cancellationToken)
    {
        List<JournalEntry> entries = new List<JournalEntry>();
        string logPath = GetLogPath(vaultPath);
        if (!File.Exists(logPath))
        {
            return entries;
        }

        byte[] aad = BuildAad(vaultId);
        string[] lines = await File.ReadAllLinesAsync(logPath, Encoding.UTF8, cancellationToken);
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            bool isLastNonEmpty = IsLastNonEmptyLine(lines, i);
            JournalEntry? entry = TryDecodeEntry(line, journalKey, aad);
            if (entry is null)
            {
                if (isLastNonEmpty)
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

    public static async Task<int> CountAsync(string vaultPath, byte[] journalKey, string vaultId, CancellationToken cancellationToken)
    {
        return (await ReadAllAsync(vaultPath, journalKey, vaultId, strict: false, cancellationToken)).Count;
    }

    /// <summary>
    /// Re-encrypts the whole journal under a new key (used by vault-password rotation). The record
    /// contents, signatures and hash-chain links are preserved verbatim - only the AES-GCM record
    /// encryption changes - so the chain anchor in the metadata stays valid. The AAD is derived from
    /// the (unchanged) vault id. No-op when there is no journal yet.
    /// </summary>
    public static async Task RewriteAsync(string vaultPath, byte[] oldJournalKey, byte[] newJournalKey, string vaultId, CancellationToken cancellationToken)
    {
        string logPath = GetLogPath(vaultPath);
        if (!File.Exists(logPath))
        {
            return;
        }

        List<JournalEntry> entries = await ReadAllAsync(vaultPath, oldJournalKey, vaultId, strict: true, cancellationToken);
        byte[] aad = BuildAad(vaultId);
        StringBuilder builder = new StringBuilder();
        foreach (JournalEntry entry in entries)
        {
            byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(entry, JsonOptions.Compact);
            EncryptedPacket packet = CryptoService.EncryptPacket(newJournalKey, plaintext, aad);
            builder.Append(JsonSerializer.Serialize(packet, JsonOptions.Compact));
            builder.Append('\n');
        }

        await AtomicFile.WriteAllTextAsync(logPath, builder.ToString(), Encoding.UTF8, cancellationToken);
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
