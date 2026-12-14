using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using FastLZMA2Net;
using TheVault.Security;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// Altering an object on disk must always be detected. In v5 everything but the chunk count and the
/// nonce/tag/ciphertext lengths is inside the ciphertext; in v4 the per-chunk header is bound into the AAD;
/// in older objects it is pinned by the authenticated object size.
/// </summary>
public sealed class ObjectTamperTests : IDisposable
{
    // v5: 12-byte header, then chunk 0: nonceLen, tagLen, cipherLen (int32 each), nonce (12), tag (16), ciphertext.
    private const int FirstChunkCiphertextLengthOffset = 20;
    private const int FirstChunkCiphertextOffset = 12 + 12 + 12 + 16;
    // v1-v4: 20-byte header, then chunk 0: compression id (1 byte) + plaintext length (int32) ...
    private const int LegacyFirstChunkCompressionOffset = 20;
    private const int LegacyFirstChunkLengthOffset = 21;
    private const string BindingId = "binding-under-test";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "thevault-tests", Guid.NewGuid().ToString("N"));
    private readonly byte[] _fileKey = CryptoService.RandomBytes(32);

    public ObjectTamperTests()
    {
        Directory.CreateDirectory(_dir);
    }

    private string ObjectPath => Path.Combine(_dir, "object.blob");

    [Fact]
    public async Task FlippedCiphertextByte_InVault_FailsReadAndExport()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync(compress: true);
        string text = string.Concat(Enumerable.Repeat("compressible line of vault text\n", 6000));
        await vault.ImportTextAsync("/root/big.txt", text);

        string blob = Directory.GetFiles(Path.Combine(vault.VaultPath, "objects"), "*.blob").Single();
        byte[] raw = await File.ReadAllBytesAsync(blob);
        raw[FirstChunkCiphertextOffset] ^= 1;
        await File.WriteAllBytesAsync(blob, raw);

        await Assert.ThrowsAnyAsync<CryptographicException>(() => vault.ReadTextAsync("/root/big.txt"));

        string output = Path.Combine(vault.Root, "exported.txt");
        await Assert.ThrowsAnyAsync<CryptographicException>(() =>
            new VaultService().ExportFileAsync(vault.Cli("export", ("vpath", "/root/big.txt"), ("out", output))));
        Assert.False(File.Exists(output));
    }

    [Fact]
    public async Task CurrentFormat_OutOfRangeCiphertextLength_IsRejected()
    {
        await VaultObjectStorageService.WriteObjectFromBytesAsync(
            CryptoService.RandomBytes(10_000), ObjectPath, BindingId, "/root/x.bin", _fileKey, compress: false, CancellationToken.None);
        byte[] raw = await File.ReadAllBytesAsync(ObjectPath);
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(FirstChunkCiphertextLengthOffset), 4);
        await File.WriteAllBytesAsync(ObjectPath, raw);

        await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(expectedSize: 10_000));
    }

    [Fact]
    public async Task CurrentFormat_ShortenedCiphertext_IsRejected()
    {
        await VaultObjectStorageService.WriteObjectFromBytesAsync(
            CryptoService.RandomBytes(10_000), ObjectPath, BindingId, "/root/x.bin", _fileKey, compress: false, CancellationToken.None);
        byte[] raw = await File.ReadAllBytesAsync(ObjectPath);
        int length = BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(FirstChunkCiphertextLengthOffset));
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(FirstChunkCiphertextLengthOffset), length - 1);
        await File.WriteAllBytesAsync(ObjectPath, raw[..^1]);

        await Assert.ThrowsAnyAsync<CryptographicException>(() => ReadAsync(expectedSize: 10_000));
    }

    [Fact]
    public async Task ReaderRejectsObjectWhoseSizeDiffersFromMetadata()
    {
        await VaultObjectStorageService.WriteObjectFromBytesAsync(
            CryptoService.RandomBytes(10_000), ObjectPath, BindingId, "/root/x.bin", _fileKey, compress: false, CancellationToken.None);

        await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(expectedSize: 12_345));
        await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(expectedSize: 9_999));
    }

    [Fact]
    public async Task LegacyV4Object_StaysReadable()
    {
        byte[] content = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("legacy v4 content ", 1000)));
        await WriteLegacyObjectAsync(4, content, compress: true);

        Assert.Equal(content, await ReadAsync(content.LongLength));
    }

    [Fact]
    public async Task LegacyV4Object_FlippedCompressionId_IsRejected()
    {
        byte[] content = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("legacy v4 content ", 1000)));
        await WriteLegacyObjectAsync(4, content, compress: true);
        byte[] raw = await File.ReadAllBytesAsync(ObjectPath);
        Assert.Equal(1, raw[LegacyFirstChunkCompressionOffset]); // LZMA2
        raw[LegacyFirstChunkCompressionOffset] = 0;
        await File.WriteAllBytesAsync(ObjectPath, raw);

        await Assert.ThrowsAnyAsync<CryptographicException>(() => ReadAsync(content.LongLength));
    }

    [Fact]
    public async Task LegacyV3Object_StaysReadable()
    {
        byte[] content = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("legacy v3 content ", 1000)));
        await WriteLegacyObjectAsync(3, content, compress: true);

        Assert.Equal(content, await ReadAsync(content.LongLength));
    }

    [Fact]
    public async Task LegacyV3Object_FlippedCompressionId_IsRejected()
    {
        // The analysis PoC: in v3 the compression id is not authenticated, and clearing it used to
        // return the raw LZMA2 stream as the file content.
        byte[] content = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("legacy v3 content ", 1000)));
        await WriteLegacyObjectAsync(3, content, compress: true);
        byte[] raw = await File.ReadAllBytesAsync(ObjectPath);
        raw[LegacyFirstChunkCompressionOffset] = 0;
        await File.WriteAllBytesAsync(ObjectPath, raw);

        await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(content.LongLength));
    }

    [Fact]
    public async Task LegacyV3Object_TamperedChunkLength_IsRejected()
    {
        byte[] content = CryptoService.RandomBytes(5_000);
        await WriteLegacyObjectAsync(3, content, compress: false);
        byte[] raw = await File.ReadAllBytesAsync(ObjectPath);
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(LegacyFirstChunkLengthOffset), 4_000);
        await File.WriteAllBytesAsync(ObjectPath, raw);

        await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(content.LongLength));
    }

    private Task<byte[]> ReadAsync(long expectedSize) =>
        VaultObjectStorageService.ReadObjectBytesAsync(ObjectPath, BindingId, _fileKey, expectedSize, CancellationToken.None);

    /// <summary>Writes a single-chunk object exactly as v0.8 (format v3) or v0.9-v0.11 (format v4) did.</summary>
    private async Task WriteLegacyObjectAsync(byte version, byte[] content, bool compress)
    {
        byte compression = 0;
        byte[] payload = content;
        if (compress)
        {
            payload = FL2.Compress(content, 4);
            compression = 1;
        }

        string aad = version == 3
            ? $"TheVault.Object:v3:{BindingId}:0/1"
            : $"TheVault.Object:v4:{BindingId}:0/1:{compression}:{content.Length}";
        byte[] objectKey = CryptoService.DeriveGcmSivKey(_fileKey, "TheVault.ObjectKey:v3:" + BindingId);
        CryptoService.EncryptedBuffer encrypted = CryptoService.EncryptGcmSiv(objectKey, payload, Encoding.UTF8.GetBytes(aad));

        using MemoryStream stream = new();
        using (BinaryWriter writer = new(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write("TVOB"u8);
            writer.Write(new byte[] { version, 0, 0, 0 });
            writer.Write(1);
            writer.Write(content.LongLength);
            writer.Write(compression);
            writer.Write(content.Length);
            writer.Write(encrypted.Nonce.Length);
            writer.Write(encrypted.Tag.Length);
            writer.Write(encrypted.Ciphertext.Length);
            writer.Write(encrypted.Nonce);
            writer.Write(encrypted.Tag);
            writer.Write(encrypted.Ciphertext);
        }

        await File.WriteAllBytesAsync(ObjectPath, stream.ToArray());
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }
}
