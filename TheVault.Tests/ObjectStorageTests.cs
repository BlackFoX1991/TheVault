using System.Buffers.Binary;
using TheVault.Security;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

public sealed class ObjectStorageTests : IDisposable
{
    private readonly string _dir;
    private readonly string _objectPath;
    private readonly byte[] _fileKey = CryptoService.RandomBytes(32);
    private const string BindingId = "binding-under-test";

    // Object layout: "TVOB"(4) + preamble(4) + chunkCount(int32) + uncompressedSize(int64) = 20 byte
    // header, then per chunk: compAlg(1) + uncompressedLen(int32) + nonceLen(int32) + tagLen(int32) +
    // cipherLen(int32) + nonce + tag + ciphertext. The ciphertext-length field of chunk 0 is at offset 33.
    private const int FirstChunkCiphertextLengthOffset = 33;
    private const int FirstChunkNonceLengthOffset = 25;

    public ObjectStorageTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "thevault-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _objectPath = Path.Combine(_dir, "object.blob");
    }

    private async Task WriteSampleObjectAsync(byte[] content)
    {
        await VaultObjectStorageService.WriteObjectFromBytesAsync(
            content, _objectPath, BindingId, "/root/sample.bin", _fileKey, compress: false, CancellationToken.None);
    }

    [Fact]
    public async Task WriteThenRead_RoundtripsContent()
    {
        byte[] content = CryptoService.RandomBytes(100_000);
        await WriteSampleObjectAsync(content);

        byte[] read = await VaultObjectStorageService.ReadObjectBytesAsync(_objectPath, BindingId, _fileKey, CancellationToken.None);

        Assert.Equal(content, read);
    }

    [Fact]
    public async Task TamperedCiphertextLength_ThrowsInvalidData_NotOutOfMemory()
    {
        await WriteSampleObjectAsync(CryptoService.RandomBytes(100_000));

        byte[] raw = await File.ReadAllBytesAsync(_objectPath);
        // Claim an absurd ciphertext length; the hardened reader must reject it before allocating.
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(FirstChunkCiphertextLengthOffset), int.MaxValue);
        await File.WriteAllBytesAsync(_objectPath, raw);

        await Assert.ThrowsAsync<InvalidDataException>(
            () => VaultObjectStorageService.ReadObjectBytesAsync(_objectPath, BindingId, _fileKey, CancellationToken.None));
    }

    [Fact]
    public async Task TamperedNonceLength_ThrowsInvalidData()
    {
        await WriteSampleObjectAsync(CryptoService.RandomBytes(100_000));

        byte[] raw = await File.ReadAllBytesAsync(_objectPath);
        BinaryPrimitives.WriteInt32LittleEndian(raw.AsSpan(FirstChunkNonceLengthOffset), 1 << 20);
        await File.WriteAllBytesAsync(_objectPath, raw);

        await Assert.ThrowsAsync<InvalidDataException>(
            () => VaultObjectStorageService.ReadObjectBytesAsync(_objectPath, BindingId, _fileKey, CancellationToken.None));
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }
}
