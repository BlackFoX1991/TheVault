using FastLZMA2Net;

namespace TheVault.Services;

internal static class VaultCompressionService
{
    public const string NoCompression = "none";
    public const string Lzma2Compression = "lzma2-fastlzma2";

    private const int CompressionLevel = 6;

    public static EncryptedPacket CreateEncryptedFilePacket(string vpath, byte[] fileKey, byte[] data, bool compress = true)
    {
        ArgumentNullException.ThrowIfNull(fileKey);
        ArgumentNullException.ThrowIfNull(data);

        byte[] aad = Encoding.UTF8.GetBytes(VfsPath.Normalize(vpath));
        CompressedPayload payload = compress ? CompressIfBeneficial(data) : new CompressedPayload(NoCompression, data);
        EncryptedPacket packet = CryptoService.EncryptAesGcm(fileKey, payload.Payload, aad);
        packet.CompressionAlgorithm = payload.Algorithm;
        packet.UncompressedSize = payload.Algorithm == NoCompression ? null : data.LongLength;
        return packet;
    }

    public static byte[] ReadDecryptedFilePacket(byte[] fileKey, string vpath, EncryptedPacket packet)
    {
        ArgumentNullException.ThrowIfNull(fileKey);
        ArgumentNullException.ThrowIfNull(packet);

        byte[] aad = Encoding.UTF8.GetBytes(VfsPath.Normalize(vpath));
        if (packet.AadBase64 != Convert.ToBase64String(aad))
        {
            throw new CryptographicException("AAD/path binding mismatch. Refusing to decrypt.");
        }

        byte[] decryptedPayload = CryptoService.DecryptPacket(fileKey, packet, aad);
        return DecompressIfNeeded(packet, decryptedPayload);
    }

    private static CompressedPayload CompressIfBeneficial(byte[] data)
    {
        if (data.Length == 0)
        {
            return new CompressedPayload(NoCompression, data);
        }

        try
        {
            byte[] compressed = FL2.Compress(data, CompressionLevel);
            if (compressed.Length >= data.Length)
            {
                return new CompressedPayload(NoCompression, data);
            }

            return new CompressedPayload(Lzma2Compression, compressed);
        }
        catch (FL2Exception ex)
        {
            throw new InvalidOperationException("LZMA2 compression failed.", ex);
        }
    }

    private static byte[] DecompressIfNeeded(EncryptedPacket packet, byte[] payload)
    {
        string compressionAlgorithm = string.IsNullOrWhiteSpace(packet.CompressionAlgorithm)
            ? NoCompression
            : packet.CompressionAlgorithm;

        if (string.Equals(compressionAlgorithm, NoCompression, StringComparison.OrdinalIgnoreCase))
        {
            return payload;
        }

        if (!string.Equals(compressionAlgorithm, Lzma2Compression, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Unsupported compression algorithm: {compressionAlgorithm}");
        }

        try
        {
            byte[] decompressed = FL2.Decompress(payload);
            if (packet.UncompressedSize.HasValue && packet.UncompressedSize.Value != decompressed.LongLength)
            {
                throw new InvalidDataException("Decompressed file size does not match the stored metadata.");
            }

            return decompressed;
        }
        catch (FL2Exception ex)
        {
            throw new InvalidDataException("LZMA2 decompression failed.", ex);
        }
    }

    private readonly record struct CompressedPayload(string Algorithm, byte[] Payload);
}
