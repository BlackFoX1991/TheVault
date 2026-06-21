using TheVault.Services;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// Proves that file payloads survive a store -> retrieve cycle byte-for-byte, regardless of text
/// encoding (the vault treats content as opaque bytes; no decode/re-encode happens on import/export).
/// </summary>
public sealed class RoundTripFidelityTests
{
    // "Grüße, ☃" is irrelevant here on purpose: these are raw Windows-1252 (ANSI) bytes, NOT UTF-8.
    // 0xFC = 'ü', 0xDF = 'ß', 0xE4 = 'ä' in code page 1252. Decoding these as UTF-8 would throw/garble,
    // so a faithful vault must never try.
    private static readonly byte[] AnsiBytes = { 0x47, 0x72, 0xFC, 0xDF, 0x65, 0x0D, 0x0A, 0x43, 0x61, 0x66, 0xE9 };

    private static byte[] AllByteValues()
    {
        byte[] bytes = new byte[256 * 4];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(i % 256);
        }
        return bytes;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WriteBytesThenReadBytes_IsByteForByteIdentical(bool compress)
    {
        using TestVault vault = await TestVault.CreateInitializedAsync(compress);
        byte[] content = AnsiBytes;

        VaultService service = new();
        await service.WriteFileBytesAsync(vault.Cli("write", ("vpath", "/root/ansi.txt")), content);
        byte[] roundTripped = await service.ReadFileBytesAsync(vault.Cli("cat", ("vpath", "/root/ansi.txt")));

        Assert.Equal(content, roundTripped);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ImportThenExport_PreservesExactBytes(bool compress)
    {
        using TestVault vault = await TestVault.CreateInitializedAsync(compress);
        byte[] content = AllByteValues();

        string sourcePath = Path.Combine(vault.Root, "source.bin");
        string exportPath = Path.Combine(vault.Root, "exported.bin");
        await File.WriteAllBytesAsync(sourcePath, content);

        VaultService service = new();
        await service.ImportFileAsync(vault.Cli("import", ("src", sourcePath), ("vpath", "/root/data.bin")));
        await service.ExportFileAsync(vault.Cli("export", ("vpath", "/root/data.bin"), ("out", exportPath)));

        Assert.Equal(content, await File.ReadAllBytesAsync(exportPath));
    }

    [Fact]
    public async Task EmptyFile_RoundTripsToZeroBytes()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();

        VaultService service = new();
        await service.WriteFileBytesAsync(vault.Cli("write", ("vpath", "/root/empty.bin")), Array.Empty<byte>());
        byte[] roundTripped = await service.ReadFileBytesAsync(vault.Cli("cat", ("vpath", "/root/empty.bin")));

        Assert.Empty(roundTripped);
    }
}
