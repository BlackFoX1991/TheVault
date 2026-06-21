using System.Text;
using TheVault.Text;
using Xunit;

namespace TheVault.Tests;

public sealed class TextEncodingServiceTests
{
    // Characters in U+00A0..U+00FF are encoded identically by Windows-1252 and ISO-8859-1, so the
    // ANSI round-trip assertions hold whether the host resolves ANSI to 1252 (Windows) or Latin1.
    private const string WesternText = "Grüße café Señor";   // "Grüße café Señor"
    private const string UnicodeText = "Grüße 日本語 — café"; // adds CJK + em dash

    [Fact]
    public void Detect_Utf8Bom()
    {
        byte[] content = new TextEncodingOption("x", "x", new UTF8Encoding(true), emitBom: true).Encode("abc");
        EncodingDetectionResult result = TextEncodingService.Detect(content);
        Assert.Equal("utf-8-bom", result.Encoding.Id);
        Assert.True(result.IsText);
    }

    [Theory]
    [InlineData("utf-16le")]
    [InlineData("utf-16be")]
    [InlineData("utf-32le")]
    [InlineData("utf-32be")]
    public void Detect_UnicodeWithBom(string expectedId)
    {
        byte[] content = TextEncodingService.GetById(expectedId).Encode(UnicodeText);
        Assert.Equal(expectedId, TextEncodingService.Detect(content).Encoding.Id);
    }

    [Fact]
    public void Detect_Utf8WithoutBom()
    {
        byte[] content = new UTF8Encoding(false).GetBytes(UnicodeText);
        EncodingDetectionResult result = TextEncodingService.Detect(content);
        Assert.Equal("utf-8", result.Encoding.Id);
        Assert.True(result.IsText);
    }

    [Fact]
    public void Detect_AnsiHighBytes_IsTextNotBinary()
    {
        // 0xFC 0xDF are valid 1252/Latin1 bytes but not a valid UTF-8 sequence -> ANSI text.
        byte[] content = { 0x47, 0x72, 0xFC, 0xDF, 0x65 };
        EncodingDetectionResult result = TextEncodingService.Detect(content);
        Assert.Equal("ansi", result.Encoding.Id);
        Assert.True(result.IsText);
    }

    [Fact]
    public void Detect_NulByte_IsBinary()
    {
        byte[] content = { 0x4D, 0x5A, 0x00, 0x01, 0x02 };
        Assert.False(TextEncodingService.Detect(content).IsText);
    }

    [Theory]
    [InlineData("utf-8")]
    [InlineData("utf-8-bom")]
    [InlineData("utf-16le")]
    [InlineData("utf-16be")]
    [InlineData("utf-32le")]
    [InlineData("utf-32be")]
    public void UnicodeOption_DecodeThenEncode_ReproducesBytes(string id)
    {
        TextEncodingOption option = TextEncodingService.GetById(id);
        byte[] original = option.Encode(UnicodeText);

        byte[] roundTripped = option.Encode(option.Decode(original));

        Assert.Equal(original, roundTripped);
    }

    [Fact]
    public void AnsiOption_DecodeThenEncode_ReproducesBytes()
    {
        TextEncodingOption ansi = TextEncodingService.GetById("ansi");
        byte[] original = ansi.Encode(WesternText);

        byte[] roundTripped = ansi.Encode(ansi.Decode(original));

        Assert.Equal(original, roundTripped);
    }

    [Fact]
    public void AllOptions_IncludesManyCodePages()
    {
        Assert.Contains(TextEncodingService.AllOptions, o => o.DisplayName.Contains("1252", StringComparison.Ordinal));
        Assert.True(TextEncodingService.AllOptions.Count > 50, "Expected the full code-page catalogue.");
    }

    [Theory]
    [InlineData("a\r\nb\r\nc", "\r\n")]
    [InlineData("a\nb\nc", "\n")]
    [InlineData("a\rb\rc", "\r")]
    [InlineData("no line breaks", "\r\n")]
    public void DetectNewline(string text, string expected)
    {
        Assert.Equal(expected, TextEncodingService.DetectNewline(text));
    }

    [Theory]
    [InlineData("utf-8")]
    [InlineData("utf-8-bom")]
    [InlineData("utf-16le")]
    [InlineData("ansi")]
    public void OpenThenSaveWithoutEditing_ReproducesOriginalBytes(string id)
    {
        // Mirrors exactly what the editor does on a no-edit save: detect, decode, keep the line ending,
        // re-encode. The result must be byte-identical to the original on-disk file.
        TextEncodingOption writer = TextEncodingService.GetById(id);
        byte[] original = writer.Encode("Zeile A\r\nGrüße café\r\nZeile C\r\n");

        EncodingDetectionResult detection = TextEncodingService.Detect(original);
        string decoded = detection.Encoding.Decode(original);
        string newline = TextEncodingService.DetectNewline(decoded);
        byte[] saved = detection.Encoding.Encode(TextEncodingService.NormalizeNewlines(decoded, newline));

        Assert.Equal(original, saved);
    }

    [Fact]
    public void NormalizeNewlines_ConvertsToTarget()
    {
        Assert.Equal("a\nb\nc", TextEncodingService.NormalizeNewlines("a\r\nb\rc", "\n"));
        Assert.Equal("a\r\nb\r\nc", TextEncodingService.NormalizeNewlines("a\nb\nc", "\r\n"));
    }
}
