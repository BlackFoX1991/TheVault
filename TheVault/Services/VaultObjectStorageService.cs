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
    private const byte LegacyFormatVersion = 1;
    private const byte GcmFormatVersion = 2;
    private const byte SivFormatVersion = 3;
    private const byte CurrentFormatVersion = 4;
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

    /// <summary>Whether <paramref name="fileName"/> has the shape of an object file this service creates
    /// (a GUID in "N" format plus the binary or legacy JSON extension). Garbage collection deletes nothing
    /// else from the objects folder.</summary>
    public static bool IsObjectFileName(string fileName)
    {
        string stem;
        if (fileName.EndsWith(BinaryObjectExtension, StringComparison.Ordinal))
        {
            stem = fileName[..^BinaryObjectExtension.Length];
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

    public static async Task<long> WriteObjectFromFileAsync(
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
        int chunkCount = ComputeChunkCount(totalBytes);
        await AtomicFile.WriteAsync(objectPath, async destinationStream =>
        {
            await WriteHeaderAsync(destinationStream, totalBytes, chunkCount, cancellationToken);

            long processedBytes = 0L;
            await ProcessChunksAsync(chunkCount, maxWorkers, cancellationToken,
                async index =>
                {
                    int count = (int)Math.Min(ChunkPlaintextBytes, totalBytes - (long)index * ChunkPlaintextBytes);
                    return await ReadExactAsync(sourceStream, count, cancellationToken);
                },
                (index, plaintext) => CreateStoredChunk(plaintext, virtualPath, bindingId, index, chunkCount, fileKey, compress),
                async chunk =>
                {
                    await WriteChunkAsync(destinationStream, chunk, cancellationToken);
                    processedBytes += chunk.UncompressedLength;
                    reportProgress?.Invoke(processedBytes, totalBytes);
                });
        }, cancellationToken, 1024 * 128);
        return totalBytes;
    }

    public static async Task WriteObjectFromBytesAsync(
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

        int chunkCount = ComputeChunkCount(content.LongLength);
        await AtomicFile.WriteAsync(objectPath, async destinationStream =>
        {
            await WriteHeaderAsync(destinationStream, content.LongLength, chunkCount, cancellationToken);

            long processedBytes = 0L;
            await ProcessChunksAsync(chunkCount, maxWorkers, cancellationToken,
                index =>
                {
                    int offset = index * ChunkPlaintextBytes;
                    return ValueTask.FromResult(content.AsMemory(offset, Math.Min(ChunkPlaintextBytes, content.Length - offset)));
                },
                (index, plaintext) => CreateStoredChunk(plaintext.ToArray(), virtualPath, bindingId, index, chunkCount, fileKey, compress),
                async chunk =>
                {
                    await WriteChunkAsync(destinationStream, chunk, cancellationToken);
                    processedBytes += chunk.UncompressedLength;
                    reportProgress?.Invoke(processedBytes, content.LongLength);
                });
        }, cancellationToken, 1024 * 128);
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
        int? maxWorkers = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(bindingId);
        ArgumentNullException.ThrowIfNull(fileKey);

        await using FileStream sourceStream = new FileStream(objectPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 128, FileOptions.Asynchronous | FileOptions.SequentialScan);
        StoredObjectHeader header = await ReadHeaderAsync(sourceStream, cancellationToken);
        EnsureExpectedSize(header, expectedSize);
        if (header.UncompressedSize > int.MaxValue)
        {
            throw new InvalidOperationException("The requested object is too large to be materialized as a byte array.");
        }

        using MemoryStream outputStream = new MemoryStream((int)header.UncompressedSize);
        try
        {
            await ReadObjectToStreamCoreAsync(sourceStream, outputStream, bindingId, fileKey, header, cancellationToken, reportProgress, maxWorkers);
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
        int? maxWorkers = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectPath);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentException.ThrowIfNullOrWhiteSpace(bindingId);
        ArgumentNullException.ThrowIfNull(fileKey);

        await using FileStream sourceStream = new FileStream(objectPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 128, FileOptions.Asynchronous | FileOptions.SequentialScan);
        StoredObjectHeader header = await ReadHeaderAsync(sourceStream, cancellationToken);
        EnsureExpectedSize(header, expectedSize);
        await ReadObjectToStreamCoreAsync(sourceStream, destination, bindingId, fileKey, header, cancellationToken, reportProgress, maxWorkers);
    }

    public static async Task ReadObjectToFileAsync(
        string objectPath,
        string outputPath,
        string bindingId,
        byte[] fileKey,
        long? expectedSize,
        CancellationToken cancellationToken,
        Action<long, long>? reportProgress = null,
        int? maxWorkers = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(bindingId);
        ArgumentNullException.ThrowIfNull(fileKey);

        await using FileStream sourceStream = new FileStream(objectPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 128, FileOptions.Asynchronous | FileOptions.SequentialScan);
        StoredObjectHeader header = await ReadHeaderAsync(sourceStream, cancellationToken);
        EnsureExpectedSize(header, expectedSize);
        await AtomicFile.WriteAsync(outputPath, destinationStream =>
            ReadObjectToStreamCoreAsync(sourceStream, destinationStream, bindingId, fileKey, header, cancellationToken, reportProgress, maxWorkers),
            cancellationToken, 1024 * 128, flushToDisk: false);
    }

    /// <summary>
    /// Re-encrypts an object chunk by chunk into a new object (new binding, and for a copy a new file
    /// key), never materializing the whole plaintext.
    /// </summary>
    internal static async Task CopyObjectAsync(
        string sourcePath, string destinationPath, string sourceBindingId, string destinationBindingId,
        string virtualPath, long expectedSize, byte[] sourceFileKey, byte[] destinationFileKey, bool compress,
        CancellationToken cancellationToken, Action<long, long> reportProgress, int? maxWorkers)
    {
        await using FileStream source = new(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 128,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        StoredObjectHeader header = await ReadHeaderAsync(source, cancellationToken);
        EnsureExpectedSize(header, expectedSize);

        await AtomicFile.WriteAsync(destinationPath, async destination =>
        {
            await WriteHeaderAsync(destination, expectedSize, header.ChunkCount, cancellationToken);
            long writtenBytes = 0;
            await ProcessChunksAsync(header.ChunkCount, maxWorkers, cancellationToken,
                _ => new ValueTask<StoredChunk>(ReadChunkAsync(source, cancellationToken)),
                (index, chunk) =>
                {
                    byte[] plaintext = DecryptChunk(chunk, sourceBindingId, index, header, sourceFileKey);
                    try
                    {
                        return CreateStoredChunk(plaintext, virtualPath, destinationBindingId, index, header.ChunkCount, destinationFileKey, compress);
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
        }, cancellationToken, 1024 * 128);
    }

    internal static async Task VerifyObjectAsync(
        string objectPath, string bindingId, byte[] fileKey, long expectedSize, CancellationToken cancellationToken, int? maxWorkers = null)
    {
        await using FileStream source = new FileStream(objectPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 128, FileOptions.Asynchronous | FileOptions.SequentialScan);
        StoredObjectHeader header = await ReadHeaderAsync(source, cancellationToken);
        EnsureExpectedSize(header, expectedSize);
        await ReadObjectToStreamCoreAsync(source, Stream.Null, bindingId, fileKey, header, cancellationToken, null, maxWorkers);
    }

    private static void EnsureExpectedSize(StoredObjectHeader header, long? expectedSize)
    {
        if (expectedSize is long size && header.UncompressedSize != size)
        {
            throw new InvalidDataException("Object header size does not match the file metadata.");
        }
    }

    /// <summary>The plaintext length chunk <paramref name="index"/> must have, given the header size.</summary>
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
        await ProcessChunksAsync(header.ChunkCount, maxWorkers, cancellationToken,
            _ => new ValueTask<StoredChunk>(ReadChunkAsync(sourceStream, cancellationToken)),
            (index, chunk) => DecryptChunk(chunk, bindingId, index, header, fileKey),
            async plaintext =>
            {
                try
                {
                    await destinationStream.WriteAsync(plaintext, cancellationToken);
                    writtenBytes += plaintext.LongLength;
                    reportProgress?.Invoke(writtenBytes, header.UncompressedSize);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(plaintext);
                }
            }, discard: plaintext => CryptographicOperations.ZeroMemory(plaintext));

        // Every chunk is length-checked in DecryptChunk, so these hold unless the header itself lies;
        // they are cheap and keep a decoded stream from ever silently differing from the header.
        if (writtenBytes != header.UncompressedSize)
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

    private static StoredChunk CreateStoredChunk(byte[] plaintextChunk, string virtualPath, string bindingId, int chunkIndex, int chunkCount, byte[] fileKey, bool compress)
    {
        byte compressionAlgorithm = CompressionNone;
        byte[] payload = plaintextChunk;
        if (compress && ShouldAttemptCompression(virtualPath, plaintextChunk.Length))
        {
            try
            {
                byte[] compressed = FL2.Compress(plaintextChunk, CompressionLevel);
                if (compressed.Length < plaintextChunk.Length)
                {
                    compressionAlgorithm = CompressionLzma2;
                    payload = compressed;
                }
            }
            catch (FL2Exception ex)
            {
                throw new InvalidOperationException("LZMA2 compression failed.", ex);
            }
        }

        byte[] aad = BuildChunkAad(bindingId, chunkIndex, chunkCount, CurrentFormatVersion, compressionAlgorithm, plaintextChunk.Length);
        byte[] objectKey = DeriveObjectKey(fileKey, bindingId);
        try
        {
            CryptoService.EncryptedBuffer encrypted = CryptoService.EncryptGcmSiv(objectKey, payload, aad);
            return new StoredChunk(compressionAlgorithm, plaintextChunk.Length, encrypted.Nonce, encrypted.Tag, encrypted.Ciphertext);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(objectKey);
        }
    }

    private static byte[] DecryptChunk(StoredChunk chunk, string bindingId, int chunkIndex, StoredObjectHeader header, byte[] fileKey)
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

    private static async Task WriteHeaderAsync(Stream stream, long uncompressedSize, int chunkCount, CancellationToken cancellationToken)
    {
        await stream.WriteAsync(Magic, cancellationToken);
        await stream.WriteAsync(new[] { CurrentFormatVersion, (byte)0, (byte)0, (byte)0 }, cancellationToken);
        await WriteInt32Async(stream, chunkCount, cancellationToken);
        await WriteInt64Async(stream, uncompressedSize, cancellationToken);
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
        if (formatVersion is not (LegacyFormatVersion or GcmFormatVersion or SivFormatVersion or CurrentFormatVersion))
        {
            throw new InvalidDataException($"Unsupported object file version: {formatVersion}");
        }

        int chunkCount = await ReadInt32Async(stream, cancellationToken);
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

    private static async Task WriteChunkAsync(Stream stream, StoredChunk chunk, CancellationToken cancellationToken)
    {
        await stream.WriteAsync(new[] { chunk.CompressionAlgorithm }, cancellationToken);
        await WriteInt32Async(stream, chunk.UncompressedLength, cancellationToken);
        await WriteInt32Async(stream, chunk.Nonce.Length, cancellationToken);
        await WriteInt32Async(stream, chunk.Tag.Length, cancellationToken);
        await WriteInt32Async(stream, chunk.Ciphertext.Length, cancellationToken);
        await stream.WriteAsync(chunk.Nonce, cancellationToken);
        await stream.WriteAsync(chunk.Tag, cancellationToken);
        await stream.WriteAsync(chunk.Ciphertext, cancellationToken);
    }

    private static async Task<StoredChunk> ReadChunkAsync(Stream stream, CancellationToken cancellationToken)
    {
        byte[] compressionAlgorithm = await ReadExactAsync(stream, 1, cancellationToken);
        int uncompressedLength = await ReadInt32Async(stream, cancellationToken);
        int nonceLength = await ReadInt32Async(stream, cancellationToken);
        int tagLength = await ReadInt32Async(stream, cancellationToken);
        int ciphertextLength = await ReadInt32Async(stream, cancellationToken);

        // Validate the length fields BEFORE allocating: they come straight off disk and a tampered or
        // corrupt object could otherwise drive a huge (or negative) allocation. The nonce/tag sizes are
        // fixed by AES-GCM; an AEAD ciphertext is the same length as its plaintext payload, which never
        // exceeds one plaintext chunk (compression only stores a payload when it is strictly smaller).
        ValidateChunkLengths(uncompressedLength, nonceLength, tagLength, ciphertextLength);

        byte[] nonce = await ReadExactAsync(stream, nonceLength, cancellationToken);
        byte[] tag = await ReadExactAsync(stream, tagLength, cancellationToken);
        byte[] ciphertext = await ReadExactAsync(stream, ciphertextLength, cancellationToken);
        return new StoredChunk(compressionAlgorithm[0], uncompressedLength, nonce, tag, ciphertext);
    }

    private static void ValidateChunkLengths(int uncompressedLength, int nonceLength, int tagLength, int ciphertextLength)
    {
        if (nonceLength != CryptoService.NonceBytes)
        {
            throw new InvalidDataException($"Object chunk has an invalid nonce length ({nonceLength}).");
        }

        if (tagLength != CryptoService.TagBytes)
        {
            throw new InvalidDataException($"Object chunk has an invalid tag length ({tagLength}).");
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
            _ => Encoding.UTF8.GetBytes(FormattableString.Invariant($"TheVault.Object:v4:{bindingId}:{chunkIndex}/{chunkCount}:{compressionAlgorithm}:{plaintextLength}"))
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

    private readonly record struct StoredObjectHeader(long UncompressedSize, int ChunkCount, byte FormatVersion);

    private readonly record struct StoredChunk(byte CompressionAlgorithm, int UncompressedLength, byte[] Nonce, byte[] Tag, byte[] Ciphertext);
}
