namespace TheVault.WinForms;

/// <summary>
/// Validates vault item names against the Windows file-naming rules so entries created/renamed in the
/// GUI stay exportable to a real filesystem: no invalid characters, no reserved device names, no
/// trailing dot/space, and a sane length. Vault paths use <c>/</c> as the separator, so callers that
/// accept a relative path validate each segment with <see cref="TryValidateRelativePath"/>.
/// </summary>
internal static class WindowsNameValidator
{
    private const int MaxSegmentLength = 255;

    private static readonly char[] InvalidNameChars = BuildInvalidNameChars();

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>Validates a single name segment (no path separators).</summary>
    public static bool TryValidateName(string? name, out string error)
    {
        string value = (name ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            error = "Enter a name.";
            return false;
        }

        if (value.Length > MaxSegmentLength)
        {
            error = $"\"{Shorten(value)}\" is too long (max {MaxSegmentLength} characters).";
            return false;
        }

        int invalidIndex = value.IndexOfAny(InvalidNameChars);
        if (invalidIndex >= 0)
        {
            error = $"\"{value}\" contains an invalid character: '{value[invalidIndex]}'. " +
                    "These are not allowed: \\ / : * ? \" < > |";
            return false;
        }

        if (value.EndsWith('.') || value.EndsWith(' '))
        {
            error = $"\"{value}\" must not end with a space or a period.";
            return false;
        }

        if (IsReservedName(value))
        {
            error = $"\"{value}\" is a reserved Windows name and cannot be used.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    /// <summary>Validates a relative vault path by checking every <c>/</c>-separated segment.</summary>
    public static bool TryValidateRelativePath(string? path, out string error)
    {
        string value = (path ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            error = "Enter a name or path.";
            return false;
        }

        string[] segments = value.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            error = "Enter a valid name or path.";
            return false;
        }

        foreach (string segment in segments)
        {
            if (!TryValidateName(segment, out error))
            {
                return false;
            }
        }

        error = string.Empty;
        return true;
    }

    /// <summary>A name is reserved when its base part (before the first dot) matches a Windows device
    /// name; Windows blocks both <c>CON</c> and <c>CON.txt</c>.</summary>
    private static bool IsReservedName(string name)
    {
        int dotIndex = name.IndexOf('.');
        string baseName = dotIndex < 0 ? name : name[..dotIndex];
        return ReservedNames.Contains(baseName.Trim());
    }

    private static char[] BuildInvalidNameChars()
    {
        HashSet<char> chars = new(Path.GetInvalidFileNameChars());
        foreach (char extra in new[] { '<', '>', ':', '"', '/', '\\', '|', '?', '*' })
        {
            chars.Add(extra);
        }

        return chars.ToArray();
    }

    private static string Shorten(string value)
    {
        return value.Length <= 40 ? value : value[..40] + "…";
    }
}
