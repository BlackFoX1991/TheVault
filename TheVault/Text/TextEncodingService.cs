using System.Globalization;

namespace TheVault.Text;

/// <summary>
/// A selectable text encoding: the underlying <see cref="System.Text.Encoding"/> plus whether a byte
/// order mark should be emitted on save. <see cref="Encode"/>/<see cref="Decode"/> keep the BOM handling
/// symmetric so a detect -> decode -> (no edit) -> encode cycle reproduces the original bytes.
/// </summary>
public sealed class TextEncodingOption
{
    public TextEncodingOption(string id, string displayName, Encoding encoding, bool emitBom)
    {
        Id = id;
        DisplayName = displayName;
        Encoding = encoding;
        EmitBom = emitBom;
    }

    public string Id { get; }

    public string DisplayName { get; }

    public Encoding Encoding { get; }

    public bool EmitBom { get; }

    public byte[] Encode(string text)
    {
        byte[] body = Encoding.GetBytes(text);
        byte[] preamble = EmitBom ? Encoding.GetPreamble() : Array.Empty<byte>();
        if (preamble.Length == 0)
        {
            return body;
        }

        byte[] result = new byte[preamble.Length + body.Length];
        Buffer.BlockCopy(preamble, 0, result, 0, preamble.Length);
        Buffer.BlockCopy(body, 0, result, preamble.Length, body.Length);
        return result;
    }

    public string Decode(byte[] content)
    {
        int offset = 0;
        if (EmitBom)
        {
            byte[] preamble = Encoding.GetPreamble();
            if (preamble.Length > 0 && content.Length >= preamble.Length
                && content.AsSpan(0, preamble.Length).SequenceEqual(preamble))
            {
                offset = preamble.Length;
            }
        }

        return Encoding.GetString(content, offset, content.Length - offset);
    }
}

/// <summary>The outcome of sniffing a byte buffer: the encoding to use and whether the content looks
/// like editable text (as opposed to binary that must stay read-only to avoid corruption).</summary>
public sealed record EncodingDetectionResult(TextEncodingOption Encoding, bool IsText);

/// <summary>
/// Detects, decodes and re-encodes text payloads while preserving the original encoding (and BOM), the
/// way a classic Notepad does. Also exposes the full catalogue of installed encodings so the editor can
/// offer a manual override. Code-page encodings (ANSI, Shift-JIS, ...) are made available by registering
/// the code-pages provider once.
/// </summary>
public static class TextEncodingService
{
    private static readonly Dictionary<string, TextEncodingOption> ById;

    static TextEncodingService()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        Encoding ansi = ResolveSystemAnsiEncoding(out int ansiCodePage);
        List<TextEncodingOption> common = new()
        {
            new TextEncodingOption("ansi", $"ANSI ({ansi.WebName}, {ansiCodePage})", ansi, emitBom: false),
            new TextEncodingOption("utf-8", "UTF-8", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), emitBom: false),
            new TextEncodingOption("utf-8-bom", "UTF-8 with BOM", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), emitBom: true),
            new TextEncodingOption("utf-16le", "UTF-16 LE", Encoding.Unicode, emitBom: true),
            new TextEncodingOption("utf-16be", "UTF-16 BE", Encoding.BigEndianUnicode, emitBom: true),
            new TextEncodingOption("utf-32le", "UTF-32 LE", Encoding.UTF32, emitBom: true),
            new TextEncodingOption("utf-32be", "UTF-32 BE", new UTF32Encoding(bigEndian: true, byteOrderMark: true), emitBom: true),
        };
        CommonOptions = common;

        List<TextEncodingOption> all = new(common);
        foreach (EncodingInfo info in Encoding.GetEncodings().OrderBy(e => e.DisplayName, StringComparer.OrdinalIgnoreCase))
        {
            all.Add(new TextEncodingOption($"cp{info.CodePage}", $"{info.DisplayName} ({info.CodePage})", info.GetEncoding(), emitBom: false));
        }
        AllOptions = all;

        ById = new Dictionary<string, TextEncodingOption>(StringComparer.OrdinalIgnoreCase);
        foreach (TextEncodingOption option in all)
        {
            ById.TryAdd(option.Id, option);
        }
    }

    /// <summary>The short list shown first (ANSI, UTF-8 variants, UTF-16/32), mirroring classic Notepad.</summary>
    public static IReadOnlyList<TextEncodingOption> CommonOptions { get; }

    /// <summary>Every installed encoding, common ones first, then all code pages by name.</summary>
    public static IReadOnlyList<TextEncodingOption> AllOptions { get; }

    public static TextEncodingOption GetById(string id)
    {
        return ById.TryGetValue(id, out TextEncodingOption? option) ? option : ById["utf-8"];
    }

    /// <summary>
    /// Sniffs the encoding the way Notepad does: a byte order mark wins; otherwise a buffer that decodes
    /// as strict UTF-8 (and uses multi-byte sequences) is UTF-8, and everything else is the system ANSI
    /// code page. A NUL byte (outside UTF-16/32) marks the content as binary, so the editor keeps it
    /// read-only instead of corrupting it on save.
    /// </summary>
    public static EncodingDetectionResult Detect(byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (content.Length == 0)
        {
            return new EncodingDetectionResult(GetById("utf-8"), IsText: true);
        }

        if (StartsWith(content, 0xEF, 0xBB, 0xBF))
        {
            return new EncodingDetectionResult(GetById("utf-8-bom"), IsText: true);
        }
        if (StartsWith(content, 0xFF, 0xFE, 0x00, 0x00))
        {
            return new EncodingDetectionResult(GetById("utf-32le"), IsText: true);
        }
        if (StartsWith(content, 0x00, 0x00, 0xFE, 0xFF))
        {
            return new EncodingDetectionResult(GetById("utf-32be"), IsText: true);
        }
        if (StartsWith(content, 0xFF, 0xFE))
        {
            return new EncodingDetectionResult(GetById("utf-16le"), IsText: true);
        }
        if (StartsWith(content, 0xFE, 0xFF))
        {
            return new EncodingDetectionResult(GetById("utf-16be"), IsText: true);
        }

        bool isAscii = true;
        bool hasNul = false;
        foreach (byte b in content)
        {
            if (b == 0)
            {
                hasNul = true;
            }
            if (b >= 0x80)
            {
                isAscii = false;
            }
        }

        if (hasNul)
        {
            // NUL bytes (with no Unicode BOM) almost always mean binary; keep it read-only.
            return new EncodingDetectionResult(GetById("ansi"), IsText: false);
        }

        if (isAscii || IsValidUtf8(content))
        {
            return new EncodingDetectionResult(GetById("utf-8"), IsText: true);
        }

        return new EncodingDetectionResult(GetById("ansi"), IsText: true);
    }

    /// <summary>Returns the dominant line-ending in <paramref name="text"/> (CRLF, LF or CR), defaulting
    /// to the platform newline for content without any line break.</summary>
    public static string DetectNewline(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        int crlf = 0, lf = 0, cr = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    crlf++;
                    i++;
                }
                else
                {
                    cr++;
                }
            }
            else if (c == '\n')
            {
                lf++;
            }
        }

        if (crlf == 0 && lf == 0 && cr == 0)
        {
            return "\r\n";
        }

        if (crlf >= lf && crlf >= cr)
        {
            return "\r\n";
        }

        return lf >= cr ? "\n" : "\r";
    }

    /// <summary>Normalizes every line-ending in <paramref name="text"/> to <paramref name="newline"/>.</summary>
    public static string NormalizeNewlines(string text, string newline)
    {
        ArgumentNullException.ThrowIfNull(text);
        string lf = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        return newline == "\n" ? lf : lf.Replace("\n", newline, StringComparison.Ordinal);
    }

    private static Encoding ResolveSystemAnsiEncoding(out int codePage)
    {
        codePage = CultureInfo.CurrentCulture.TextInfo.ANSICodePage;
        try
        {
            if (codePage > 0)
            {
                return Encoding.GetEncoding(codePage);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            // Fall through to the Latin1 fallback below.
        }

        // ISO-8859-1 maps every byte 0x00-0xFF to U+0000-U+00FF, so it round-trips losslessly when the
        // platform has no usable ANSI code page (e.g. non-Windows).
        codePage = Encoding.Latin1.CodePage;
        return Encoding.Latin1;
    }

    private static bool IsValidUtf8(byte[] content)
    {
        try
        {
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(content);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    private static bool StartsWith(byte[] content, params byte[] prefix)
    {
        if (content.Length < prefix.Length)
        {
            return false;
        }

        for (int i = 0; i < prefix.Length; i++)
        {
            if (content[i] != prefix[i])
            {
                return false;
            }
        }

        return true;
    }
}
