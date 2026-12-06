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
    // AAD, so removing a chunk makes the remaining chunks fail authentication. v1 objects stay
    // readable.
    private const byte LegacyFormatVersion = 1;
    private const byte GcmFormatVersion = 2;
    private const byte CurrentFormatVersion = 3;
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

    public static async Task<byte[]> ReadObjectBytesAsync(
        string objectPath,
        string bindingId,
        byte[] fileKey,
        CancellationToken cancellationToken,
        Action<long, long>? reportProgress = null,
        int? maxWorkers = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(bindingId);
        ArgumentNullException.ThrowIfNull(fileKey);

        await using FileStream sourceStream = new FileStream(objectPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 128, FileOptions.Asynchronous | FileOptions.SequentialScan);
        StoredObjectHeader header = await ReadHeaderAsync(sourceStream, cancellationToken);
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

    public static async Task ReadObjectToFileAsync(
        string objectPath,
        string outputPath,
        string bindingId,
        byte[] fileKey,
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
        await AtomicFile.WriteAsync(outputPath, destinationStream =>
            ReadObjectToStreamCoreAsync(sourceStream, destinationStream, bindingId, fileKey, header, cancellationToken, reportProgress, maxWorkers),
            cancellationToken, 1024 * 128, flushToDisk: false);
    }

    internal static async Task CopyObjectAsync(
        string sourcePath, string destinationPath, string sourceBindingId, string destinationBindingId,
        string virtualPath, long expectedSize, byte[] fileKey, bool compress, CancellationToken cancellationToken,
        Action<long, long> reportProgress, int? maxWorkers)
    {
        await using FileStream source = new(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 128,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        StoredObjectHeader header = await ReadHeaderAsync(source, cancellationToken);
        if (header.UncompressedSize != expectedSize)
            throw new InvalidDataException("Object header size does not match the file metadata.");

        await AtomicFile.WriteAsync(destinationPath, async destination =>
        {
            await WriteHeaderAsync(destination, expectedSize, header.ChunkCount, cancellationToken);
            long writtenBytes = 0;
            await ProcessChunksAsync(header.ChunkCount, maxWorkers, cancellationToken,
                _ => new ValueTask<StoredChunk>(ReadChunkAsync(source, cancellationToken)),
                (index, chunk) =>
                {
                    byte[] plaintext = DecryptChunk(chunk, sourceBindingId, index, header.ChunkCount, header.FormatVersion, fileKey);
                    try
                    {
                        int expectedLength = (int)Math.Min(ChunkPlaintextBytes, expectedSize - (long)index * ChunkPlaintextBytes);
                        if (plaintext.Length != expectedLength)
                            throw new InvalidDataException("Decoded object chunk size does not match the file metadata.");
                        return CreateStoredChunk(plaintext, virtualPath, destinationBindingId, index, header.ChunkCount, fileKey, compress);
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
        if (header.UncompressedSize != expectedSize)
        {
            throw new InvalidDataException("Object header size does not match the file metadata.");
        }

        long decodedSize = await ReadObjectToStreamCoreAsync(source, Stream.Null, bindingId, fileKey, header, cancellationToken, null, maxWorkers);
        if (decodedSize != expectedSize || source.Position != source.Length)
        {
            throw new InvalidDataException("Decoded object size or end of file does not match the file metadata.");
        }
    }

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
            (index, chunk) => DecryptChunk(chunk, bindingId, index, header.ChunkCount, header.FormatVersion, fileKey),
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

        byte[] aad = BuildChunkAad(bindingId, chunkIndex, chunkCount, CurrentFormatVersion);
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

    private static byte[] DecryptChunk(StoredChunk chunk, string bindingId, int chunkIndex, int chunkCount, byte formatVersion, byte[] fileKey)
    {
        byte[] aad = BuildChunkAad(bindingId, chunkIndex, chunkCount, formatVersion);
        byte[] payload;
        if (formatVersion == CurrentFormatVersion)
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
        if (formatVersion is not (LegacyFormatVersion or GcmFormatVersion or CurrentFormatVersion))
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

    private static byte[] BuildChunkAad(string bindingId, int chunkIndex, int chunkCount, byte formatVersion)
    {
        return formatVersion switch
        {
            LegacyFormatVersion => Encoding.UTF8.GetBytes($"TheVault.Object:{bindingId}:{chunkIndex}"),
            GcmFormatVersion => Encoding.UTF8.GetBytes($"TheVault.Object:v2:{bindingId}:{chunkIndex}/{chunkCount}"),
            _ => Encoding.UTF8.GetBytes(FormattableString.Invariant($"TheVault.Object:v3:{bindingId}:{chunkIndex}/{chunkCount}"))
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
