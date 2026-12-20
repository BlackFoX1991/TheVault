using System.Buffers.Binary;
using FastLZMA2Net;

namespace TheVault.Services;

internal static class VaultObjectStorageService
{
    public const string BinaryObjectExtension = ".blob";

    private const int ChunkPlaintextBytes = 4 * 1024 * 1024;
    private const int MinimumCompressionBytes = 8 * 1024;

    // v1 bound each chunk's AAD to (bindingId, chunkIndex) only, which leaves the (plaintext) chunk
    // count in the header unauthenticated - an attacker with file access could drop trailing chunks
    // and silently truncate the decrypted file. v2 additionally binds the total chunk count into the
    // AAD, so removing a chunk makes the remaining chunks fail authentication. v3 switched to
    // AES-GCM-SIV with a per-object key. v4 also binds each chunk's compression id and plaintext
    // length into the AAD, so the (plaintext) chunk header can no longer be altered at all.
    // Older objects stay readable; their chunk lengths are checked against the authenticated size.
    // v5 hides the size: the header carries only the chunk count, each chunk keeps its compression id
    // and lengths inside the ciphertext, and the content is padded to its Padmé size class
    // (SizePadding.PadObjectLength), so the object file reveals only that class.
    private const byte LegacyFormatVersion = 1;
    private const byte GcmFormatVersion = 2;
    private const byte SivFormatVersion = 3;
    private const byte LengthBoundFormatVersion = 4;
    private const byte CurrentFormatVersion = 5;

    /// <summary>v5 chunk plaintext: compression id (1) + content length (int32) + payload length (int32), then
    /// the payload and zero padding up to the chunk's capacity.</summary>
    private const int PaddedChunkHeaderBytes = 9;
    private const byte CompressionNone = 0;
    private const byte CompressionLzma2 = 1;
    private const int CompressionLevel = 4;

    private static readonly byte[] Magic = "TVOB"u8.ToArray();

    private static readonly HashSet<string> PrecompressedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".7z", ".avi", ".bz2", ".cab", ".docx", ".epub", ".gif", ".gz", ".heic", ".jpeg", ".jpg", ".m4a", ".m4v",
        ".mkv", ".mov", ".mp3", ".mp4", ".odt", ".ogg", ".ogv", ".opus", ".pdf", ".png", ".pptx", ".rar", ".svgz",
        ".tgz", ".vsix", ".webm", ".webp", ".xlsx", ".xz", ".zip"
    };

    public static string CreateObjectName()
    {
        return Guid.NewGuid().ToString("N") + BinaryObjectExtension;
    }

    public static string CreateBindingId()
    {
        return Guid.NewGuid().ToString("N");
    }

    /// <summary>Whether <paramref name="fileName"/> has the shape of an object file TheVault creates: a GUID
    /// in "N" format plus ".blob", or the legacy JSON objects of the first versions ("&lt;guid&gt;.blob.json").
    /// Object paths are built only from such names, garbage collection deletes nothing else from the objects
    /// folder, and backups copy exactly these files.</summary>
    public static bool IsObjectFileName(string fileName)
    {
        const string legacyExtension = ".blob.json";
        string stem;
        if (fileName.EndsWith(BinaryObjectExtension, StringComparison.Ordinal))
        {
            stem = fileName[..^BinaryObjectExtension.Length];
        }
        else if (fileName.EndsWith(legacyExtension, StringComparison.Ordinal))
        {
            stem = fileName[..^legacyExtension.Length];
        }
        else if (fileName.EndsWith(".json", StringComparison.Ordinal))
        {
            stem = fileName[..^".json".Length];
        }
        else
        {
            return false;
        }

        return stem.Length == 32 && stem.All(char.IsAsciiHexDigitLower);
    }

    public static bool IsLegacyObjectName(string objectName)
    {
        return objectName.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether the object at <paramref name="objectPath"/> already uses the current format (v5),
    /// judged by its header alone; no key needed.</summary>
    public static async Task<bool> IsCurrentFormatAsync(string objectPath, CancellationToken cancellationToken)
    {
        await using FileStream stream = new FileStream(objectPath, FileMode.Open, FileAccess.Read, FileShare.Read, 16, FileOptions.Asynchronous);
        byte[] head = new byte[Magic.Length + 1];
        int read = await stream.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, cancellationToken);
        return read == head.Length && head.AsSpan(0, Magic.Length).SequenceEqual(Magic) && head[Magic.Length] >= CurrentFormatVersion;
    }

    /// <summary>Encrypts a file into a new object. Returns the content size and the SHA-256 of the object
    /// file as written (its fingerprint for the content signature).</summary>
    public static async Task<(long Size, string Sha256)> WriteObjectFromFileAsync(
        string sourcePath,
        string objectPath,
        string bindingId,
        string virtualPath,
        byte[] fileKey,
        bool compress,
        CancellationToken cancellationToken,
        Action<long, long>? reportProgress = null,
        int? maxWorkers = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(bindingId);
        ArgumentException.ThrowIfNullOrWhiteSpace(virtualPath);
        ArgumentNullException.ThrowIfNull(fileKey);

        await using FileStream sourceStream = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 128, FileOptions.Asynchronous | FileOptions.SequentialScan);
        long totalBytes = sourceStream.Length;
        PaddedLayout layout = PaddedLayout.For(totalBytes);
        string sha256 = string.Empty;
        await AtomicFile.WriteAsync(objectPath, async fileStream =>
        {
            using Sha256Stream destinationStream = new(fileStream);
            await WriteHeaderAsync(destinationStream, layout.ChunkCount, cancellationToken);

            long processedBytes = 0L;
            await ProcessChunksAsync(layout.ChunkCount, maxWorkers, cancellationToken,
                async index => await ReadExactAsync(sourceStream, layout.ContentLengthOf(index), cancellationToken),
                (index, plaintext) => CreateStoredChunk(plaintext, virtualPath, bindingId, index, layout, fileKey, compress),
                async chunk =>
                {
                    await WriteChunkAsync(destinationStream, chunk, cancellationToken);
                    processedBytes += chunk.UncompressedLength;
                    reportProgress?.Invoke(processedBytes, totalBytes);
                });
            sha256 = destinationStream.HashHex;
        }, cancellationToken, 1024 * 128);
        return (totalBytes, sha256);
    }

    /// <summary>Encrypts bytes into a new object. Returns the SHA-256 of the object file as written.</summary>
    public static async Task<string> WriteObjectFromBytesAsync(
        byte[] content,
        string objectPath,
        string bindingId,
        string virtualPath,
        byte[] fileKey,
        bool compress,
        CancellationToken cancellationToken,
        Action<long, long>? reportProgress = null,
        int? maxWorkers = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(bindingId);
        ArgumentException.ThrowIfNullOrWhiteSpace(virtualPath);
        ArgumentNullException.ThrowIfNull(fileKey);

        PaddedLayout layout = PaddedLayout.For(content.LongLength);
        string sha256 = string.Empty;
        await AtomicFile.WriteAsync(objectPath, async fileStream =>
        {
            using Sha256Stream destinationStream = new(fileStream);
            await WriteHeaderAsync(destinationStream, layout.ChunkCount, cancellationToken);

            long processedBytes = 0L;
            await ProcessChunksAsync(layout.ChunkCount, maxWorkers, cancellationToken,
                index =>
                {
                    int length = layout.ContentLengthOf(index);
                    int offset = length == 0 ? 0 : index * ChunkPlaintextBytes;
                    return ValueTask.FromResult(content.AsMemory(offset, length));
                },
                (index, plaintext) => CreateStoredChunk(plaintext.ToArray(), virtualPath, bindingId, index, layout, fileKey, compress),
                async chunk =>
                {
                    await WriteChunkAsync(destinationStream, chunk, cancellationToken);
                    processedBytes += chunk.UncompressedLength;
                    reportProgress?.Invoke(processedBytes, content.LongLength);
                });
            sha256 = destinationStream.HashHex;
        }, cancellationToken, 1024 * 128);
        return sha256;
    }

    /// <param name="expectedSize">The file size recorded in the (authenticated) vault metadata; the
    /// object's plaintext header must agree with it. <c>null</c> only for callers without metadata.</param>
    public static async Task<byte[]> ReadObjectBytesAsync(
        string objectPath,
        string bindingId,
        byte[] fileKey,
        long? expectedSize,
        CancellationToken cancellationToken,
        Action<long, long>? reportProgress = null,
        int? maxWorkers = null,
        string? expectedSha256 = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(bindingId);
        ArgumentNullException.ThrowIfNull(fileKey);

        await using FileStream fileStream = new FileStream(objectPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 128, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using Sha256Stream sourceStream = new(fileStream);
        StoredObjectHeader header = await ReadHeaderAsync(sourceStream, cancellationToken);
        header = EnsureExpectedSize(header, expectedSize);
        if (header.UncompressedSize > int.MaxValue)
        {
            throw new InvalidOperationException("The requested object is too large to be materialized as a byte array.");
        }

        using MemoryStream outputStream = new MemoryStream((int)Math.Max(0, header.UncompressedSize));
        try
        {
            await ReadObjectToStreamCoreAsync(sourceStream, outputStream, bindingId, fileKey, header, cancellationToken, reportProgress, maxWorkers);
            EnsureFingerprint(sourceStream, expectedSha256);
            return outputStream.ToArray();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(outputStream.GetBuffer());
        }
    }

    /// <summary>Decrypts an object into <paramref name="destination"/> (left open), after checking its
    /// size against <paramref name="expectedSize"/> from the vault metadata.</summary>
    public static async Task ReadObjectToStreamAsync(
        string objectPath,
        Stream destination,
        string bindingId,
        byte[] fileKey,
        long expectedSize,
        CancellationToken cancellationToken,
        Action<long, long>? reportProgress = null,
        int? maxWorkers = null,
        string? expectedSha256 = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectPath);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentException.ThrowIfNullOrWhiteSpace(bindingId);
        ArgumentNullException.ThrowIfNull(fileKey);

        await using FileStream fileStream = new FileStream(objectPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 128, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using Sha256Stream sourceStream = new(fileStream);
        StoredObjectHeader header = await ReadHeaderAsync(sourceStream, cancellationToken);
        header = EnsureExpectedSize(header, expectedSize);
        await ReadObjectToStreamCoreAsync(sourceStream, destination, bindingId, fileKey, header, cancellationToken, reportProgress, maxWorkers);
        EnsureFingerprint(sourceStream, expectedSha256);
    }

    public static async Task ReadObjectToFileAsync(
        string objectPath,
        string outputPath,
        string bindingId,
        byte[] fileKey,
        long? expectedSize,
        CancellationToken cancellationToken,
        Action<long, long>? reportProgress = null,
        int? maxWorkers = null,
        string? expectedSha256 = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(bindingId);
        ArgumentNullException.ThrowIfNull(fileKey);

        await using FileStream fileStream = new FileStream(objectPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 128, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using Sha256Stream sourceStream = new(fileStream);
        StoredObjectHeader header = await ReadHeaderAsync(sourceStream, cancellationToken);
        header = EnsureExpectedSize(header, expectedSize);
        // The fingerprint is checked before the output is put in place: a mismatch leaves no file.
        await AtomicFile.WriteAsync(outputPath, async destinationStream =>
            {
                await ReadObjectToStreamCoreAsync(sourceStream, destinationStream, bindingId, fileKey, header, cancellationToken, reportProgress, maxWorkers);
                EnsureFingerprint(sourceStream, expectedSha256);
            },
            cancellationToken, 1024 * 128, flushToDisk: false);
    }

    /// <summary>
    /// Re-encrypts an object chunk by chunk into a new object (new binding, and for a copy a new file
    /// key), never materializing the whole plaintext.
    /// </summary>
    /// <returns>The SHA-256 of the new object file.</returns>
    internal static async Task<string> CopyObjectAsync(
        string sourcePath, string destinationPath, string sourceBindingId, string destinationBindingId,
        string virtualPath, long expectedSize, byte[] sourceFileKey, byte[] destinationFileKey, bool compress,
        CancellationToken cancellationToken, Action<long, long> reportProgress, int? maxWorkers, string? expectedSourceSha256 = null)
    {
        await using FileStream sourceFile = new(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 128,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        using Sha256Stream source = new(sourceFile);
        StoredObjectHeader header = await ReadHeaderAsync(source, cancellationToken);
        header = EnsureExpectedSize(header, expectedSize);
        PaddedLayout layout = PaddedLayout.For(expectedSize);
        string sha256 = string.Empty;

        await AtomicFile.WriteAsync(destinationPath, async destinationFile =>
        {
            using Sha256Stream destination = new(destinationFile);
            await WriteHeaderAsync(destination, layout.ChunkCount, cancellationToken);
            long writtenBytes = 0;
            // Content sits at the same 4 MiB offsets in every format; a v5 object may end in chunks of pure
            // padding that an older source does not have (and an empty v1-v4 object has no chunk at all).
            int sourceChunks = header.ChunkCount;
            if (sourceChunks > layout.ChunkCount)
                throw new InvalidDataException("Object chunk count does not match the file metadata.");
            await ProcessChunksAsync(layout.ChunkCount, maxWorkers, cancellationToken,
                async index => index < sourceChunks ? await ReadChunkAsync(source, header.FormatVersion, cancellationToken) : (StoredChunk?)null,
                (index, chunk) =>
                {
                    byte[] plaintext = chunk is StoredChunk stored
                        ? DecryptChunk(stored, sourceBindingId, index, header, sourceFileKey)
                        : Array.Empty<byte>();
                    try
                    {
                        if (plaintext.Length != layout.ContentLengthOf(index))
                            throw new InvalidDataException("Object chunk length does not match the object size.");
                        return CreateStoredChunk(plaintext, virtualPath, destinationBindingId, index, layout, destinationFileKey, compress);
                    }
                    finally
                    {
                        CryptographicOperations.ZeroMemory(plaintext);
                    }
                },
                async chunk =>
                {
                    await WriteChunkAsync(destination, chunk, cancellationToken);
                    writtenBytes += chunk.UncompressedLength;
                    reportProgress(writtenBytes, expectedSize);
                });
            if (source.Position != source.Length)
                throw new InvalidDataException("Unexpected trailing data in the object.");
            EnsureFingerprint(source, expectedSourceSha256);
            sha256 = destination.HashHex;
        }, cancellationToken, 1024 * 128);
        return sha256;
    }

    internal static async Task VerifyObjectAsync(
        string objectPath, string bindingId, byte[] fileKey, long expectedSize, CancellationToken cancellationToken, int? maxWorkers = null,
        string? expectedSha256 = null)
    {
        await using FileStream sourceFile = new FileStream(objectPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 128, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using Sha256Stream source = new(sourceFile);
        StoredObjectHeader header = await ReadHeaderAsync(source, cancellationToken);
        header = EnsureExpectedSize(header, expectedSize);
        await ReadObjectToStreamCoreAsync(source, Stream.Null, bindingId, fileKey, header, cancellationToken, null, maxWorkers);
        EnsureFingerprint(source, expectedSha256);
    }

    /// <summary>The SHA-256 of an object file (lower-case hex), read without decrypting it.</summary>
    internal static async Task<string> ComputeFingerprintAsync(string objectPath, CancellationToken cancellationToken)
    {
        await using FileStream source = new FileStream(objectPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 128, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using SHA256 sha = SHA256.Create();
        return Convert.ToHexStringLower(await sha.ComputeHashAsync(source, cancellationToken));
    }

    /// <summary>
    /// Compares the hash of the object file just read with the fingerprint the content signature names.
    /// Anyone who can read a file knows its file key and could encrypt other content under it; only the
    /// fingerprint tells the object the writer signed from such a substitute.
    /// </summary>
    private static void EnsureFingerprint(Sha256Stream source, string? expectedSha256)
    {
        if (expectedSha256 is null)
            return;
        if (source.CanSeek && source.Position != source.Length)
            throw new InvalidDataException("Unexpected trailing data in the object.");
        if (!string.Equals(source.HashHex, expectedSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The file object does not match the fingerprint its content signature names: it was replaced or damaged.");
    }

    /// <summary>
    /// Checks the header against the size from the (authenticated) vault metadata. A v5 header carries no
    /// size: its chunk count must match the padded layout of that size, which the returned header then
    /// carries for the per-chunk checks. Without a size (callers without metadata) a v5 object is still
    /// decoded completely, every chunk checked for internal consistency.
    /// </summary>
    private static StoredObjectHeader EnsureExpectedSize(StoredObjectHeader header, long? expectedSize)
    {
        if (header.FormatVersion >= CurrentFormatVersion)
        {
            if (expectedSize is not long size)
                return header;
            if (size < 0)
                throw new InvalidDataException("Object size in the file metadata is negative.");
            PaddedLayout layout = PaddedLayout.For(size);
            if (header.ChunkCount != layout.ChunkCount)
                throw new InvalidDataException("Object chunk count does not match the file metadata.");
            return header with { UncompressedSize = size, Layout = layout };
        }

        if (expectedSize is long expected && header.UncompressedSize != expected)
        {
            throw new InvalidDataException("Object header size does not match the file metadata.");
        }
        return header;
    }

    /// <summary>The plaintext length chunk <paramref name="index"/> of a v1-v4 object must have, given the header size.</summary>
    private static int ExpectedChunkLength(StoredObjectHeader header, int index) =>
        (int)Math.Min(ChunkPlaintextBytes, header.UncompressedSize - (long)index * ChunkPlaintextBytes);

    private static async Task<long> ReadObjectToStreamCoreAsync(
        Stream sourceStream,
        Stream destinationStream,
        string bindingId,
        byte[] fileKey,
        StoredObjectHeader header,
        CancellationToken cancellationToken,
        Action<long, long>? reportProgress,
        int? maxWorkers = null)
    {
        long writtenBytes = 0L;
        bool sawPartialChunk = false;
        await ProcessChunksAsync(header.ChunkCount, maxWorkers, cancellationToken,
            _ => new ValueTask<StoredChunk>(ReadChunkAsync(sourceStream, header.FormatVersion, cancellationToken)),
            (index, chunk) => DecryptChunk(chunk, bindingId, index, header, fileKey),
            async plaintext =>
            {
                try
                {
                    // Content fills chunks from the front: after a partial chunk only padding may follow.
                    if (sawPartialChunk && plaintext.Length != 0)
                        throw new InvalidDataException("Object content is not contiguous.");
                    sawPartialChunk |= plaintext.Length < ChunkPlaintextBytes;
                    await destinationStream.WriteAsync(plaintext, cancellationToken);
                    writtenBytes += plaintext.LongLength;
                    reportProgress?.Invoke(writtenBytes, Math.Max(writtenBytes, header.UncompressedSize));
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(plaintext);
                }
            }, discard: plaintext => CryptographicOperations.ZeroMemory(plaintext));

        // Every chunk is length-checked in DecryptChunk, so these hold unless the header itself lies;
        // they are cheap and keep a decoded stream from ever silently differing from the header.
        if (header.UncompressedSize >= 0 && writtenBytes != header.UncompressedSize)
        {
            throw new InvalidDataException("Decoded object size does not match the object header.");
        }

        if (sourceStream.CanSeek && sourceStream.Position != sourceStream.Length)
        {
            throw new InvalidDataException("Unexpected trailing data in the object.");
        }

        return writtenBytes;
    }

    private static async Task ProcessChunksAsync<TInput, TOutput>(
        int chunkCount, int? maxWorkers, CancellationToken cancellationToken,
        Func<int, ValueTask<TInput>> read, Func<int, TInput, TOutput> transform, Func<TOutput, ValueTask> write,
        Action<TOutput>? discard = null)
    {
        int workers = VaultExecutionOptions.ResolveFileWorkers(maxWorkers, chunkCount);
        if (workers == 1)
        {
            for (int index = 0; index < chunkCount; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await write(transform(index, await read(index)));
            }
            return;
        }

        // Stream reads and writes stay ordered while CPU work overlaps I/O within the worker limit.
        var pending = new Queue<Task<TOutput>>(workers);
        try
        {
            for (int index = 0; index < chunkCount; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int chunkIndex = index;
                TInput input = await read(chunkIndex);
                pending.Enqueue(Task.Run(() => transform(chunkIndex, input), cancellationToken));
                if (pending.Count == workers)
                    await write(await pending.Dequeue());
            }

            while (pending.TryDequeue(out Task<TOutput>? work))
                await write(await work);
        }
        catch
        {
            // The caller can release its file key as soon as this method returns.
            while (pending.TryDequeue(out Task<TOutput>? work))
            {
                try
                {
                    TOutput result = await work;
                    discard?.Invoke(result);
                }
                catch { }
            }
            throw;
        }
    }

    /// <summary>
    /// Encrypts one v5 chunk: the content (exactly <see cref="PaddedLayout.ContentLengthOf"/> bytes) behind
    /// a small header, padded with zeros to the chunk's capacity. A compressed chunk is padded to the size
    /// class of its compressed payload instead, and only when that is smaller than the plain capacity.
    /// </summary>
    private static StoredChunk CreateStoredChunk(byte[] content, string virtualPath, string bindingId, int chunkIndex, PaddedLayout layout, byte[] fileKey, bool compress)
    {
        if (content.Length != layout.ContentLengthOf(chunkIndex))
        {
            throw new InvalidOperationException("Chunk content does not match the object layout.");
        }

        int capacity = layout.CapacityOf(chunkIndex);
        byte compressionAlgorithm = CompressionNone;
        byte[] payload = content;
        if (compress && ShouldAttemptCompression(virtualPath, content.Length))
        {
            try
            {
                byte[] compressed = FL2.Compress(content, CompressionLevel);
                // Same rule as for the whole object: Padmé, at least 1 KiB, so a small file does not show its compressed size.
                int compressedCapacity = (int)SizePadding.PadObjectLength(compressed.Length);
                if (compressedCapacity < capacity)
                {
                    compressionAlgorithm = CompressionLzma2;
                    payload = compressed;
                    capacity = compressedCapacity;
                }
                else
                {
                    CryptographicOperations.ZeroMemory(compressed);
                }
            }
            catch (FL2Exception ex)
            {
                throw new InvalidOperationException("LZMA2 compression failed.", ex);
            }
        }

        byte[] plaintext = new byte[PaddedChunkHeaderBytes + capacity];
        try
        {
            plaintext[0] = compressionAlgorithm;
            BinaryPrimitives.WriteInt32LittleEndian(plaintext.AsSpan(1), content.Length);
            BinaryPrimitives.WriteInt32LittleEndian(plaintext.AsSpan(5), payload.Length);
            payload.CopyTo(plaintext, PaddedChunkHeaderBytes);
            byte[] aad = BuildChunkAad(bindingId, chunkIndex, layout.ChunkCount, CurrentFormatVersion, 0, 0);
            byte[] objectKey = DeriveObjectKey(fileKey, bindingId);
            try
            {
                CryptoService.EncryptedBuffer encrypted = CryptoService.EncryptGcmSiv(objectKey, plaintext, aad);
                return new StoredChunk(compressionAlgorithm, content.Length, encrypted.Nonce, encrypted.Tag, encrypted.Ciphertext);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(objectKey);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
            if (!ReferenceEquals(payload, content))
            {
                CryptographicOperations.ZeroMemory(payload);
            }
        }
    }

    private static byte[] DecryptChunk(StoredChunk chunk, string bindingId, int chunkIndex, StoredObjectHeader header, byte[] fileKey) =>
        header.FormatVersion >= CurrentFormatVersion
            ? DecryptPaddedChunk(chunk, bindingId, chunkIndex, header, fileKey)
            : DecryptLegacyChunk(chunk, bindingId, chunkIndex, header, fileKey);

    /// <summary>
    /// Decrypts a v5 chunk and returns its content. Everything inside the ciphertext is authenticated, so
    /// these checks catch a writer that did not follow the format, not an outside change: lengths in range,
    /// zero padding, and (when the file size is known) the exact content length and capacity the padded
    /// layout prescribes.
    /// </summary>
    private static byte[] DecryptPaddedChunk(StoredChunk chunk, string bindingId, int chunkIndex, StoredObjectHeader header, byte[] fileKey)
    {
        byte[] aad = BuildChunkAad(bindingId, chunkIndex, header.ChunkCount, header.FormatVersion, 0, 0);
        byte[] objectKey = DeriveObjectKey(fileKey, bindingId);
        byte[] plaintext;
        try
        {
            plaintext = CryptoService.DecryptGcmSiv(objectKey, chunk.Nonce, chunk.Ciphertext, chunk.Tag, aad);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(objectKey);
        }

        try
        {
            if (plaintext.Length < PaddedChunkHeaderBytes)
            {
                throw new InvalidDataException("Object chunk is too short.");
            }

            byte compression = plaintext[0];
            int contentLength = BinaryPrimitives.ReadInt32LittleEndian(plaintext.AsSpan(1));
            int payloadLength = BinaryPrimitives.ReadInt32LittleEndian(plaintext.AsSpan(5));
            int capacity = plaintext.Length - PaddedChunkHeaderBytes;
            if (contentLength is < 0 or > ChunkPlaintextBytes || payloadLength < 0 || payloadLength > capacity)
            {
                throw new InvalidDataException("Object chunk lengths are out of range.");
            }

            if (plaintext.AsSpan(PaddedChunkHeaderBytes + payloadLength).ContainsAnyExcept((byte)0))
            {
                throw new InvalidDataException("Object chunk padding is not zero.");
            }

            if (header.Layout is PaddedLayout layout)
            {
                if (contentLength != layout.ContentLengthOf(chunkIndex))
                {
                    throw new InvalidDataException("Object chunk length does not match the object size.");
                }

                int expectedCapacity = layout.CapacityOf(chunkIndex);
                if (compression == CompressionNone ? capacity != expectedCapacity : capacity > expectedCapacity)
                {
                    throw new InvalidDataException("Object chunk capacity does not match the object size.");
                }
            }

            if (compression == CompressionNone)
            {
                if (payloadLength != contentLength)
                {
                    throw new InvalidDataException("Object chunk length does not match its payload.");
                }

                return plaintext.AsSpan(PaddedChunkHeaderBytes, contentLength).ToArray();
            }

            if (compression != CompressionLzma2)
            {
                throw new InvalidDataException($"Unsupported object compression algorithm id: {compression}");
            }

            byte[] compressed = plaintext.AsSpan(PaddedChunkHeaderBytes, payloadLength).ToArray();
            try
            {
                byte[] decompressed = FL2.Decompress(compressed);
                if (decompressed.Length != contentLength)
                {
                    CryptographicOperations.ZeroMemory(decompressed);
                    throw new InvalidDataException("Chunk length mismatch after decompression.");
                }

                return decompressed;
            }
            catch (FL2Exception ex)
            {
                throw new InvalidDataException("LZMA2 decompression failed.", ex);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(compressed);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    /// <summary>Decrypts a chunk of a v1-v4 object, whose compression id and length sit outside the ciphertext.</summary>
    private static byte[] DecryptLegacyChunk(StoredChunk chunk, string bindingId, int chunkIndex, StoredObjectHeader header, byte[] fileKey)
    {
        // The chunk's plaintext length is fully determined by the (authenticated) object size. In
        // objects before v4 the per-chunk header fields are not covered by the AEAD tag, so enforce it
        // here: together with the payload-length check below this pins an uncompressed chunk to its
        // exact bytes and turns a flipped compression id into an error instead of garbage output.
        int expectedLength = ExpectedChunkLength(header, chunkIndex);
        if (chunk.UncompressedLength != expectedLength)
        {
            throw new InvalidDataException("Object chunk length does not match the object size.");
        }

        byte formatVersion = header.FormatVersion;
        byte[] aad = BuildChunkAad(bindingId, chunkIndex, header.ChunkCount, formatVersion, chunk.CompressionAlgorithm, chunk.UncompressedLength);
        byte[] payload;
        if (formatVersion >= SivFormatVersion)
        {
            byte[] objectKey = DeriveObjectKey(fileKey, bindingId);
            try
            {
                payload = CryptoService.DecryptGcmSiv(objectKey, chunk.Nonce, chunk.Ciphertext, chunk.Tag, aad);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(objectKey);
            }
        }
        else
        {
            payload = CryptoService.DecryptAesGcmRaw(fileKey, chunk.Nonce, chunk.Ciphertext, chunk.Tag, aad);
        }
        if (chunk.CompressionAlgorithm == CompressionNone)
        {
            if (payload.Length != expectedLength)
            {
                CryptographicOperations.ZeroMemory(payload);
                throw new InvalidDataException("Object chunk length does not match the object size.");
            }

            return payload;
        }

        try
        {
            if (chunk.CompressionAlgorithm != CompressionLzma2)
                throw new InvalidDataException($"Unsupported object compression algorithm id: {chunk.CompressionAlgorithm}");
            byte[] decompressed = FL2.Decompress(payload);
            if (decompressed.Length != chunk.UncompressedLength)
            {
                CryptographicOperations.ZeroMemory(decompressed);
                throw new InvalidDataException("Chunk length mismatch after decompression.");
            }

            return decompressed;
        }
        catch (FL2Exception ex)
        {
            throw new InvalidDataException("LZMA2 decompression failed.", ex);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(payload);
        }
    }

    private static bool ShouldAttemptCompression(string virtualPath, int plaintextLength)
    {
        if (plaintextLength < MinimumCompressionBytes)
        {
            return false;
        }

        string extension = Path.GetExtension(virtualPath);
        return extension.Length == 0 || !PrecompressedExtensions.Contains(extension);
    }

    private static async Task WriteHeaderAsync(Stream stream, int chunkCount, CancellationToken cancellationToken)
    {
        await stream.WriteAsync(Magic, cancellationToken);
        await stream.WriteAsync(new[] { CurrentFormatVersion, (byte)0, (byte)0, (byte)0 }, cancellationToken);
        await WriteInt32Async(stream, chunkCount, cancellationToken);
    }

    private static async Task<StoredObjectHeader> ReadHeaderAsync(Stream stream, CancellationToken cancellationToken)
    {
        byte[] magic = await ReadExactAsync(stream, Magic.Length, cancellationToken);
        if (!magic.AsSpan().SequenceEqual(Magic))
        {
            throw new InvalidDataException("Unsupported object file format.");
        }

        byte[] preamble = await ReadExactAsync(stream, 4, cancellationToken);
        byte formatVersion = preamble[0];
        if (formatVersion is not (LegacyFormatVersion or GcmFormatVersion or SivFormatVersion or LengthBoundFormatVersion or CurrentFormatVersion))
        {
            throw new InvalidDataException($"Unsupported object file version: {formatVersion}");
        }

        int chunkCount = await ReadInt32Async(stream, cancellationToken);
        if (formatVersion >= CurrentFormatVersion)
        {
            // No size in the header: it comes from the vault metadata (EnsureExpectedSize). Every v5
            // object has at least one chunk, since even empty content is padded.
            if (chunkCount < 1)
            {
                throw new InvalidDataException("Object header is inconsistent (no chunks).");
            }

            return new StoredObjectHeader(-1, chunkCount, formatVersion);
        }

        long uncompressedSize = await ReadInt64Async(stream, cancellationToken);

        // The chunk count is derived solely from the (plaintext) size, independent of compression, so
        // the two header fields must agree. Rejecting an inconsistent header bounds the allocation in
        // ReadObjectBytesAsync and turns a tampered/corrupt header into a clear error rather than a
        // truncated read or an oversized buffer.
        if (uncompressedSize < 0 || chunkCount < 0 || chunkCount != ComputeChunkCount(uncompressedSize))
        {
            throw new InvalidDataException("Object header is inconsistent (size/chunk-count mismatch).");
        }

        return new StoredObjectHeader(uncompressedSize, chunkCount, formatVersion);
    }

    /// <summary>Writes a v5 chunk: nonce, tag and ciphertext lengths, then the three buffers.</summary>
    private static async Task WriteChunkAsync(Stream stream, StoredChunk chunk, CancellationToken cancellationToken)
    {
        await WriteInt32Async(stream, chunk.Nonce.Length, cancellationToken);
        await WriteInt32Async(stream, chunk.Tag.Length, cancellationToken);
        await WriteInt32Async(stream, chunk.Ciphertext.Length, cancellationToken);
        await stream.WriteAsync(chunk.Nonce, cancellationToken);
        await stream.WriteAsync(chunk.Tag, cancellationToken);
        await stream.WriteAsync(chunk.Ciphertext, cancellationToken);
    }

    private static async Task<StoredChunk> ReadChunkAsync(Stream stream, byte formatVersion, CancellationToken cancellationToken)
    {
        byte compressionAlgorithm = CompressionNone;
        int uncompressedLength = -1;
        if (formatVersion < CurrentFormatVersion)
        {
            compressionAlgorithm = (await ReadExactAsync(stream, 1, cancellationToken))[0];
            uncompressedLength = await ReadInt32Async(stream, cancellationToken);
        }

        int nonceLength = await ReadInt32Async(stream, cancellationToken);
        int tagLength = await ReadInt32Async(stream, cancellationToken);
        int ciphertextLength = await ReadInt32Async(stream, cancellationToken);

        // Validate the length fields BEFORE allocating: they come straight off disk and a tampered or
        // corrupt object could otherwise drive a huge (or negative) allocation. The nonce/tag sizes are
        // fixed by AES-GCM; an AEAD ciphertext is the same length as its plaintext, which never exceeds one
        // chunk (plus the small v5 chunk header).
        ValidateChunkLengths(formatVersion, uncompressedLength, nonceLength, tagLength, ciphertextLength);

        byte[] nonce = await ReadExactAsync(stream, nonceLength, cancellationToken);
        byte[] tag = await ReadExactAsync(stream, tagLength, cancellationToken);
        byte[] ciphertext = await ReadExactAsync(stream, ciphertextLength, cancellationToken);
        return new StoredChunk(compressionAlgorithm, uncompressedLength, nonce, tag, ciphertext);
    }

    private static void ValidateChunkLengths(byte formatVersion, int uncompressedLength, int nonceLength, int tagLength, int ciphertextLength)
    {
        if (nonceLength != CryptoService.NonceBytes)
        {
            throw new InvalidDataException($"Object chunk has an invalid nonce length ({nonceLength}).");
        }

        if (tagLength != CryptoService.TagBytes)
        {
            throw new InvalidDataException($"Object chunk has an invalid tag length ({tagLength}).");
        }

        if (formatVersion >= CurrentFormatVersion)
        {
            if (ciphertextLength is < PaddedChunkHeaderBytes or > ChunkPlaintextBytes + PaddedChunkHeaderBytes)
            {
                throw new InvalidDataException($"Object chunk has an out-of-range ciphertext length ({ciphertextLength}).");
            }

            return;
        }

        if (uncompressedLength is < 0 or > ChunkPlaintextBytes)
        {
            throw new InvalidDataException($"Object chunk has an out-of-range plaintext length ({uncompressedLength}).");
        }

        if (ciphertextLength is < 0 or > ChunkPlaintextBytes)
        {
            throw new InvalidDataException($"Object chunk has an out-of-range ciphertext length ({ciphertextLength}).");
        }
    }

    internal static byte[] BuildChunkAad(string bindingId, int chunkIndex, int chunkCount, byte formatVersion, byte compressionAlgorithm, int plaintextLength)
    {
        return formatVersion switch
        {
            LegacyFormatVersion => Encoding.UTF8.GetBytes($"TheVault.Object:{bindingId}:{chunkIndex}"),
            GcmFormatVersion => Encoding.UTF8.GetBytes($"TheVault.Object:v2:{bindingId}:{chunkIndex}/{chunkCount}"),
            SivFormatVersion => Encoding.UTF8.GetBytes(FormattableString.Invariant($"TheVault.Object:v3:{bindingId}:{chunkIndex}/{chunkCount}")),
            LengthBoundFormatVersion => Encoding.UTF8.GetBytes(FormattableString.Invariant($"TheVault.Object:v4:{bindingId}:{chunkIndex}/{chunkCount}:{compressionAlgorithm}:{plaintextLength}")),
            // v5: compression id and lengths are inside the ciphertext, so the AAD binds the position only.
            _ => Encoding.UTF8.GetBytes(FormattableString.Invariant($"TheVault.Object:v5:{bindingId}:{chunkIndex}/{chunkCount}"))
        };
    }

    private static byte[] DeriveObjectKey(byte[] fileKey, string bindingId) =>
        CryptoService.DeriveGcmSivKey(fileKey, "TheVault.ObjectKey:v3:" + bindingId);

    private static int ComputeChunkCount(long contentLength)
    {
        return contentLength == 0L
            ? 0
            : (int)((contentLength + ChunkPlaintextBytes - 1L) / ChunkPlaintextBytes);
    }

    private static async Task<byte[]> ReadExactAsync(Stream stream, int length, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[length];
        int totalRead = 0;
        while (totalRead < length)
        {
            int bytesRead = await stream.ReadAsync(buffer.AsMemory(totalRead, length - totalRead), cancellationToken);
            if (bytesRead == 0)
            {
                throw new EndOfStreamException("Unexpected end of object stream.");
            }

            totalRead += bytesRead;
        }

        return buffer;
    }

    private static Task WriteInt32Async(Stream stream, int value, CancellationToken cancellationToken)
    {
        return stream.WriteAsync(BitConverter.GetBytes(value), cancellationToken).AsTask();
    }

    private static Task WriteInt64Async(Stream stream, long value, CancellationToken cancellationToken)
    {
        return stream.WriteAsync(BitConverter.GetBytes(value), cancellationToken).AsTask();
    }

    private static async Task<int> ReadInt32Async(Stream stream, CancellationToken cancellationToken)
    {
        byte[] buffer = await ReadExactAsync(stream, sizeof(int), cancellationToken);
        return BitConverter.ToInt32(buffer, 0);
    }

    private static async Task<long> ReadInt64Async(Stream stream, CancellationToken cancellationToken)
    {
        byte[] buffer = await ReadExactAsync(stream, sizeof(long), cancellationToken);
        return BitConverter.ToInt64(buffer, 0);
    }

    /// <summary><paramref name="UncompressedSize"/> is -1 for a v5 header until the metadata size is known;
    /// <paramref name="Layout"/> is set once it is (see <see cref="EnsureExpectedSize"/>).</summary>
    private readonly record struct StoredObjectHeader(long UncompressedSize, int ChunkCount, byte FormatVersion, PaddedLayout? Layout = null);

    private readonly record struct StoredChunk(byte CompressionAlgorithm, int UncompressedLength, byte[] Nonce, byte[] Tag, byte[] Ciphertext);

    /// <summary>
    /// How a v5 object lays out <paramref name="ContentLength"/> bytes: padded to
    /// <paramref name="PaddedLength"/> (<see cref="SizePadding.PadObjectLength"/>) and cut into 4 MiB
    /// chunks. Content fills the chunks from the front; the last chunk, or the last two, may hold only padding.
    /// </summary>
    private readonly record struct PaddedLayout(long ContentLength, long PaddedLength, int ChunkCount)
    {
        public static PaddedLayout For(long contentLength)
        {
            long padded = SizePadding.PadObjectLength(contentLength);
            long count = (padded + ChunkPlaintextBytes - 1) / ChunkPlaintextBytes;
            if (count > int.MaxValue)
            {
                throw new InvalidDataException("Object is too large.");
            }

            return new PaddedLayout(contentLength, padded, (int)count);
        }

        public int CapacityOf(int index) => (int)Math.Min(ChunkPlaintextBytes, PaddedLength - (long)index * ChunkPlaintextBytes);

        public int ContentLengthOf(int index) => (int)Math.Clamp(ContentLength - (long)index * ChunkPlaintextBytes, 0, ChunkPlaintextBytes);
    }
}
