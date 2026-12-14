using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using TheVault.Api;
using TheVault.Models;
using TheVault.Security;
using TheVault.Serialization;
using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// Object format v5 and padded JSON documents: what lies on disk reveals only a size class, never the
/// exact size of a file, a folder listing or a journal record.
/// </summary>
public sealed class ObjectPaddingTests : IDisposable
{
    private const int Chunk = 4 * 1024 * 1024;
    private const int HeaderBytes = 12;          // "TVOB", version, chunk count
    private const int ChunkOverheadBytes = 12 + 12 + 16 + 9; // three lengths, nonce, tag, inner chunk header
    private const string BindingId = "binding-under-test";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "thevault-tests", Guid.NewGuid().ToString("N"));
    private readonly byte[] _fileKey = CryptoService.RandomBytes(32);

    public ObjectPaddingTests()
    {
        Directory.CreateDirectory(_dir);
    }

    private string ObjectPath => Path.Combine(_dir, "object.blob");

    [Theory]
    [InlineData(0L, 0L)]
    [InlineData(1L, 1L)]
    [InlineData(9L, 10L)]
    [InlineData(1000L, 1024L)]
    [InlineData(1024L, 1024L)]
    [InlineData(1025L, 1088L)]
    [InlineData(4_194_303L, 4_194_304L)]
    [InlineData(10_000_000L, 10_223_616L)]
    public void Padme_KnownValues(long length, long padded)
    {
        Assert.Equal(padded, SizePadding.Padme(length));
    }

    [Fact]
    public void Padme_IsMonotonicIdempotentAndBounded()
    {
        long previous = 0;
        var random = new Random(4711);
        for (long length = 1; length < 1L << 40; length += 1 + (long)(random.NextDouble() * length / 7))
        {
            long padded = SizePadding.Padme(length);
            Assert.True(padded >= length);
            Assert.True(padded >= previous);
            Assert.Equal(padded, SizePadding.Padme(padded));
            if (length >= 1024)
                Assert.True(padded - length <= length * 0.12, $"overhead too large for {length}");
            previous = padded;
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(1023)]
    [InlineData(1024)]
    [InlineData(1025)]
    [InlineData(Chunk - 1)]
    [InlineData(Chunk)]
    [InlineData(Chunk + 1)]
    [InlineData(10_000_000)]
    public async Task ObjectLength_DependsOnlyOnTheSizeClass(int size)
    {
        byte[] content = CryptoService.RandomBytes(size);
        await WriteAsync(content);

        Assert.Equal(ExpectedObjectLength(size), new FileInfo(ObjectPath).Length);
        Assert.Equal(content, await ReadAsync(size));
        await VaultObjectStorageService.VerifyObjectAsync(ObjectPath, BindingId, _fileKey, size, CancellationToken.None);
    }

    [Fact]
    public async Task SizesOfOneClass_AreIndistinguishableOnDisk()
    {
        await WriteAsync(CryptoService.RandomBytes(5_000));
        byte[] first = await File.ReadAllBytesAsync(ObjectPath);
        await WriteAsync(CryptoService.RandomBytes(5_100));
        byte[] second = await File.ReadAllBytesAsync(ObjectPath);

        Assert.Equal(first.Length, second.Length);
        Assert.Equal(first[..HeaderBytes], second[..HeaderBytes]);  // the header holds no size
        Assert.Equal(5, first[4]);
    }

    [Fact]
    public async Task CompressedObject_IsSmallerAndRoundtrips()
    {
        byte[] content = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("very compressible vault text\n", 20_000)));
        await VaultObjectStorageService.WriteObjectFromBytesAsync(content, ObjectPath, BindingId, "/root/a.txt", _fileKey, compress: true, CancellationToken.None);

        Assert.True(new FileInfo(ObjectPath).Length < content.Length / 4);
        Assert.Equal(content, await ReadAsync(content.Length));
    }

    [Fact]
    public async Task SmallCompressedObject_KeepsTheMinimumSize()
    {
        byte[] content = Encoding.UTF8.GetBytes(new string('a', 900));
        await VaultObjectStorageService.WriteObjectFromBytesAsync(content, ObjectPath, BindingId, "/root/a.txt", _fileKey, compress: true, CancellationToken.None);

        Assert.Equal(ExpectedObjectLength(0), new FileInfo(ObjectPath).Length);
        Assert.Equal(content, await ReadAsync(content.Length));
    }

    [Fact]
    public async Task NonZeroPadding_IsRejected()
    {
        byte[] content = CryptoService.RandomBytes(100);
        await WriteManualV5Async(content, contentLength: content.Length, capacity: 1024, padByte: 1);

        InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(content.Length));
        Assert.Contains("padding", error.Message);
    }

    [Fact]
    public async Task CapacityOtherThanTheLayout_IsRejected()
    {
        byte[] content = CryptoService.RandomBytes(100);
        await WriteManualV5Async(content, contentLength: content.Length, capacity: 512, padByte: 0);

        await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(content.Length));
    }

    [Fact]
    public async Task CopyOfAnEmptyLegacyObject_GetsAPaddingChunk()
    {
        // An empty v4 object has no chunk at all; its v5 copy has one chunk of padding.
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write("TVOB"u8);
            writer.Write(new byte[] { 4, 0, 0, 0 });
            writer.Write(0);
            writer.Write(0L);
            writer.Flush();
            await File.WriteAllBytesAsync(ObjectPath, stream.ToArray());
        }
        string copy = Path.Combine(_dir, "copy.blob");

        await VaultObjectStorageService.CopyObjectAsync(ObjectPath, copy, BindingId, "binding-2", "/root/empty.txt", 0,
            _fileKey, _fileKey, compress: false, CancellationToken.None, (_, _) => { }, null);

        Assert.Equal(ExpectedObjectLength(0), new FileInfo(copy).Length);
        Assert.Empty(await VaultObjectStorageService.ReadObjectBytesAsync(copy, "binding-2", _fileKey, 0, CancellationToken.None));
    }

    [Fact]
    public async Task JsonDocuments_ArePaddedToTheirSizeClass()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/docs"));
        await vault.ImportTextAsync("/root/docs/a.txt", "a");

        string[] documents = Directory.GetFiles(Path.Combine(vault.VaultPath, "segments"), "*.seg")
            .Concat(Directory.GetFiles(vault.VaultPath, "*.enc"))
            .ToArray();
        Assert.NotEmpty(documents);
        foreach (string document in documents)
        {
            EncryptedPacket packet = JsonSerializer.Deserialize<EncryptedPacket>(await File.ReadAllTextAsync(document), JsonOptions.Pretty)!;
            int length = Convert.FromBase64String(packet.CipherBase64).Length;
            Assert.True(length >= SizePadding.MinimumJsonBytes);
            Assert.Equal(length, SizePadding.Padme(length));
        }
        foreach (string line in await File.ReadAllLinesAsync(Directory.GetFiles(Path.Combine(vault.VaultPath, "journal")).Single()))
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;
            EncryptedPacket packet = JsonSerializer.Deserialize<EncryptedPacket>(line, JsonOptions.Compact)!;
            Assert.True(Convert.FromBase64String(packet.CipherBase64).Length >= SizePadding.MinimumJsonBytes);
        }
    }

    [Fact]
    public async Task UnchangedSegments_AreNotRewrittenDespitePadding()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/docs"));
        await vault.RunAsync("mkdir", ("vpath", "/root/other"));
        await vault.ImportTextAsync("/root/docs/a.txt", "a");
        await vault.ImportTextAsync("/root/other/b.txt", "b");
        string[] before = vault.CommittedStateFiles().Where(file => file.StartsWith("segments/", StringComparison.Ordinal)).ToArray();

        await vault.WriteTextAsync("/root/other/b.txt", "b2");

        string[] after = vault.CommittedStateFiles().Where(file => file.StartsWith("segments/", StringComparison.Ordinal)).ToArray();
        // Only the listing of /root/other changed; every other segment file keeps its name.
        Assert.Equal(before.Length, after.Length);
        Assert.Single(after.Except(before));
    }

    [Fact]
    public async Task UpgradeObjects_ConvertsFilesVersionsAndTrash_WithoutNewVersions()
    {
        // The v0.8 fixture holds format-v3 objects: writing one file keeps its old object as a version,
        // deleting another moves its old object to the trash, and the third stays current.
        var clock = new ManualClock { Now = new DateTimeOffset(2027, 1, 4, 9, 0, 0, TimeSpan.Zero) };
        VaultService.ClockOverride.Value = clock;
        try
        {
            using TestVault vault = TestVault.CreateFromFixture("v0.8");
            using VaultClient client = vault.Client();
            await vault.WriteTextAsync("/root/shared/a.txt", "changed text");
            await client.DeleteAsync("/root/private/secret.txt");
            string objects = Path.Combine(vault.VaultPath, "objects");
            Assert.Equal(3, Directory.GetFiles(objects).Count(blob => File.ReadAllBytes(blob)[4] == 3));
            int journalBefore = (await client.GetJournalAsync()).TotalEntries;

            VaultObjectUpgradeResult result = await client.UpgradeObjectsAsync();

            Assert.Equal(new VaultObjectUpgradeResult(3, 0), result);
            Assert.Equal(4, vault.LiveObjectFiles().Length);
            Assert.All(vault.LiveObjectFiles(), blob => Assert.Equal(5, File.ReadAllBytes(blob)[4]));
            VaultJournalView journal = await client.GetJournalAsync();
            Assert.Equal(journalBefore + 1, journal.TotalEntries);
            Assert.True(journal.ChainValid);
            Assert.Contains(journal.Entries, entry => entry.Type == "upgrade-objects");
            Assert.Equal("changed text", await vault.ReadTextAsync("/root/shared/a.txt"));
            Assert.Equal("nested text", await vault.ReadTextAsync("/root/shared/deep/er/nested.txt"));
            VaultFileHistoryView history = await client.GetHistoryAsync("/root/shared/a.txt");
            Assert.Single(history.Versions);
            using (var buffer = new MemoryStream())
            {
                await client.ExportVersionToStreamAsync("/root/shared/a.txt", 1, buffer);
                Assert.Equal("shared text", Encoding.UTF8.GetString(buffer.ToArray()));
            }
            VaultTrashEntry trash = Assert.Single(await client.GetTrashAsync());
            await client.RestoreFromTrashAsync(trash.Id);
            Assert.Equal("top secret", await vault.ReadTextAsync("/root/private/secret.txt"));
            Assert.True((await client.VerifyReportAsync()).IsComplete);

            Assert.Equal(0, (await client.UpgradeObjectsAsync()).Upgraded);
        }
        finally
        {
            VaultService.ClockOverride.Value = null;
        }
    }

    [Fact]
    public async Task UpgradeObjects_IsOwnerOnly()
    {
        using TestVault vault = TestVault.CreateFromFixture("v0.8");
        using VaultClient bob = vault.Client(vault.FixtureBob);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => bob.UpgradeObjectsAsync());
    }

    private static long ExpectedObjectLength(long contentLength)
    {
        long padded = SizePadding.PadObjectLength(contentLength);
        long chunks = (padded + Chunk - 1) / Chunk;
        return HeaderBytes + chunks * ChunkOverheadBytes + padded;
    }

    private Task WriteAsync(byte[] content) =>
        VaultObjectStorageService.WriteObjectFromBytesAsync(content, ObjectPath, BindingId, "/root/x.bin", _fileKey, compress: false, CancellationToken.None);

    private Task<byte[]> ReadAsync(long expectedSize) =>
        VaultObjectStorageService.ReadObjectBytesAsync(ObjectPath, BindingId, _fileKey, expectedSize, CancellationToken.None);

    /// <summary>Writes a one-chunk v5 object by hand, to check what the reader accepts.</summary>
    private async Task WriteManualV5Async(byte[] content, int contentLength, int capacity, byte padByte)
    {
        byte[] plaintext = new byte[9 + capacity];
        plaintext[0] = 0;
        BinaryPrimitives.WriteInt32LittleEndian(plaintext.AsSpan(1), contentLength);
        BinaryPrimitives.WriteInt32LittleEndian(plaintext.AsSpan(5), content.Length);
        content.CopyTo(plaintext, 9);
        plaintext.AsSpan(9 + content.Length).Fill(padByte);
        byte[] objectKey = CryptoService.DeriveGcmSivKey(_fileKey, "TheVault.ObjectKey:v3:" + BindingId);
        CryptoService.EncryptedBuffer encrypted = CryptoService.EncryptGcmSiv(objectKey, plaintext, Encoding.UTF8.GetBytes($"TheVault.Object:v5:{BindingId}:0/1"));

        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write("TVOB"u8);
            writer.Write(new byte[] { 5, 0, 0, 0 });
            writer.Write(1);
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
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException) { }
    }
}
