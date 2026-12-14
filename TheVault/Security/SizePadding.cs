namespace TheVault.Security;

/// <summary>
/// Length hiding for everything TheVault writes. A ciphertext is as long as its plaintext, so without
/// padding the size of every file, folder listing and journal record would be visible on disk.
/// <para>
/// Padmé (Nikitin et al., "Reducing Metadata Leakage from Encrypted Files and Communication with
/// PURBs", PETS 2019) rounds a length up so that only the top O(log log L) bits stay visible: the
/// overhead is at most about 12 % (less for large values) and lengths that differ only in their low
/// bits end up in the same size class.
/// </para>
/// </summary>
public static class SizePadding
{
    /// <summary>Smallest padded size of a file object: everything up to 1 KiB looks the same.</summary>
    public const int MinimumObjectBytes = 1024;

    /// <summary>Smallest padded size of an encrypted JSON document (index, segment, record, journal entry).</summary>
    public const int MinimumJsonBytes = 256;

    /// <summary>The Padmé size class of <paramref name="length"/> (≥ <paramref name="length"/>).</summary>
    public static long Padme(long length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        if (length < 2)
            return length;
        int exponent = 63 - (int)long.LeadingZeroCount(length);         // floor(log2 L)
        int exponentBits = 32 - int.LeadingZeroCount(exponent);         // floor(log2 E) + 1
        int lastBits = exponent - exponentBits;
        long mask = (1L << lastBits) - 1;
        return (length + mask) & ~mask;
    }

    /// <summary>The padded length of a file object with <paramref name="contentLength"/> bytes of content.</summary>
    public static long PadObjectLength(long contentLength) => Math.Max(MinimumObjectBytes, Padme(contentLength));

    /// <summary>
    /// Returns <paramref name="json"/> followed by spaces up to its size class. Trailing whitespace is
    /// valid JSON, so every reader (including older TheVault versions) parses the padded document as is.
    /// The caller owns (and zeroes) both arrays.
    /// </summary>
    public static byte[] PadJson(byte[] json)
    {
        ArgumentNullException.ThrowIfNull(json);
        long target = Math.Max(MinimumJsonBytes, Padme(json.Length));
        byte[] padded = new byte[target];
        json.CopyTo(padded, 0);
        padded.AsSpan(json.Length).Fill((byte)' ');
        return padded;
    }

    /// <summary>
    /// The length of the JSON document in <paramref name="padded"/> without its padding. Compact JSON
    /// never ends in whitespace, so this restores the exact bytes the writer serialized.
    /// </summary>
    public static int JsonLength(ReadOnlySpan<byte> padded)
    {
        int length = padded.Length;
        while (length > 0 && padded[length - 1] == (byte)' ')
            length--;
        return length;
    }
}
