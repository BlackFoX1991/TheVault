using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using FastLZMA2Net;
using TheVault.Security;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// The per-chunk header (compression id, plaintext length) sits outside the ciphertext. Altering it
/// must always be detected: in v4 it is bound into the AAD, in older objects it is pinned by the
/// authenticated object size.
/// </summary>
public sealed class ObjectTamperTests : IDisposable
{
    // 20-byte object header, then chunk 0: compression id (1 byte) + plaintext length (int32) ...
    private const int FirstChunkCompressionOffset = 20;
    private const int FirstChunkLengthOffset = 21;
    private const string BindingId = "binding-under-test";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "thevault-tests", Guid.NewGuid().ToString("N"));
    private readonly byte[] _fileKey = CryptoService.RandomBytes(32);

    public ObjectTamperTests()
    {
        Directory.CreateDirectory(_dir);
    }

    private string ObjectPath => Path.Combine(_dir, "object.blob");

    [Fact]
    public async Task FlippedCompressionId_InVault_FailsReadAndExport()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync(compress: true);
        string text = string.Concat(Enumerable.Repeat("compressible line of vault text\n", 6000));
        await vault.ImportTextAsync("/root/big.txt", text);

        string blob = Directory.GetFiles(Path.Combine(vault.VaultPath, "objects"), "*.blob").Single();
        byte[] raw = await File.ReadAllBytesAsync(blob);
        Assert.Equal(1, raw[FirstChunkCompressionOffset]); // LZMA2
        raw[FirstChunkCompressionOffset] = 0;
        await File.WriteAllBytesAsync(blob, raw);

        await Assert.ThrowsAnyAsync<CryptographicException>(() => vault.ReadTextAsync("/root/big.txt"));

        string output = Path.Combine(vault.Root, "exported.txt");
        await Assert.ThrowsAnyAsync<CryptographicException>(() =>
            new VaultService().ExportFileAsync(vault.Cli("export", ("vpath", "/root/big.txt"), ("out", output))));
        Assert.False(File.Exists(output));
    }

    [Fact]
    public async Task CurrentFormat_TamperedChunkLength_IsRejected()
    {
        await VaultObjectStorageService.WriteObjectFromBytesAsync(
            CryptoService.RandomBytes(10_000), ObjectPath, BindingId, "/root/x.bin", _fileKey, compress: false, CancellationToken.None);
        byte[] raw = await File.ReadAllBytesAsync(ObjectPath);
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(FirstChunkLengthOffset), 9_999);
        await File.WriteAllBytesAsync(ObjectPath, raw);

        await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(expectedSize: 10_000));
    }

    [Fact]
    public async Task ReaderRejectsObjectWhoseSizeDiffersFromMetadata()
    {
        await VaultObjectStorageService.WriteObjectFromBytesAsync(
            CryptoService.RandomBytes(10_000), ObjectPath, BindingId, "/root/x.bin", _fileKey, compress: false, CancellationToken.None);

        await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(expectedSize: 12_345));
    }

    [Fact]
    public async Task LegacyV3Object_StaysReadable()
    {
        byte[] content = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("legacy v3 content ", 1000)));
        await WriteV3ObjectAsync(content, compress: true);

        Assert.Equal(content, await ReadAsync(content.LongLength));
    }

    [Fact]
    public async Task LegacyV3Object_FlippedCompressionId_IsRejected()
    {
        // The analysis PoC: in v3 the compression id is not authenticated, and clearing it used to
        // return the raw LZMA2 stream as the file content.
        byte[] content = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("legacy v3 content ", 1000)));
        await WriteV3ObjectAsync(content, compress: true);
        byte[] raw = await File.ReadAllBytesAsync(ObjectPath);
        raw[FirstChunkCompressionOffset] = 0;
        await File.WriteAllBytesAsync(ObjectPath, raw);

        await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(content.LongLength));
    }

    [Fact]
    public async Task LegacyV3Object_TamperedChunkLength_IsRejected()
    {
        byte[] content = CryptoService.RandomBytes(5_000);
        await WriteV3ObjectAsync(content, compress: false);
        byte[] raw = await File.ReadAllBytesAsync(ObjectPath);
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(FirstChunkLengthOffset), 4_000);
        await File.WriteAllBytesAsync(ObjectPath, raw);

        await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(content.LongLength));
    }

    private Task<byte[]> ReadAsync(long expectedSize) =>
        VaultObjectStorageService.ReadObjectBytesAsync(ObjectPath, BindingId, _fileKey, expectedSize, CancellationToken.None);

    /// <summary>Writes a single-chunk object exactly as v0.8 (format v3) did.</summary>
    private async Task WriteV3ObjectAsync(byte[] content, bool compress)
    {
        byte compression = 0;
        byte[] payload = content;
        if (compress)
        {
            payload = FL2.Compress(content, 4);
            compression = 1;
        }

        byte[] objectKey = CryptoService.DeriveGcmSivKey(_fileKey, "TheVault.ObjectKey:v3:" + BindingId);
        CryptoService.EncryptedBuffer encrypted = CryptoService.EncryptGcmSiv(
            objectKey, payload, Encoding.UTF8.GetBytes($"TheVault.Object:v3:{BindingId}:0/1"));

        using MemoryStream stream = new();
        using (BinaryWriter writer = new(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write("TVOB"u8);
            writer.Write(new byte[] { 3, 0, 0, 0 });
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
