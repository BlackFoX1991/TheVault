using System.Buffers;

namespace TheVault.Vfs;

public static class VfsPath
{
    // Characters a NEW name must not contain. Fixed rather than Path.GetInvalidFileNameChars(), which
    // differs per OS: the vault is portable, so a name must stay addressable wherever it is opened, and
    // checking existing paths against the host OS made vaults created elsewhere partly unreachable.
    // This set is the Windows one, so every name can also be exported to any file system.
    private static readonly SearchValues<char> InvalidNameChars = SearchValues.Create(
        "<>:\"/\\|?*\0\u0001\u0002\u0003\u0004\u0005\u0006\u0007\u0008\u0009\u000A\u000B\u000C\u000D\u000E\u000F" +
        "\u0010\u0011\u0012\u0013\u0014\u0015\u0016\u0017\u0018\u0019\u001A\u001B\u001C\u001D\u001E\u001F");

    // Device names Windows reserves in every folder, with or without an extension ("NUL.txt" too).
    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM\u00B9", "COM\u00B2", "COM\u00B3",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT\u00B9", "LPT\u00B2", "LPT\u00B3"
    };

    /// <summary>
    /// Validates the last segment of a path that is about to be CREATED (mkdir, import, new file, move or
    /// copy target): no characters Windows rejects, no trailing dot or space and no reserved device name
    /// (CON, NUL.txt, COM1, ...), so every new name can be exported to any file system. Existing names are
    /// never re-validated, so they stay reachable on every platform.
    /// </summary>
    public static void ValidateNewName(string? path)
    {
        string name = NameOf(path);
        if (name == "/" || name.AsSpan().IndexOfAny(InvalidNameChars) >= 0)
        {
            throw new ArgumentException("Invalid name: " + name + " (names must not contain < > : \" / \\ | ? * or control characters).");
        }

        if (name.EndsWith('.') || name.EndsWith(' '))
        {
            throw new ArgumentException("Invalid name: " + name + " (names must not end with a dot or a space).");
        }

        int dot = name.IndexOf('.');
        string stem = (dot < 0 ? name : name[..dot]).TrimEnd(' ');
        if (ReservedDeviceNames.Contains(stem))
        {
            throw new ArgumentException("Invalid name: " + name + " (" + stem.ToUpperInvariant() + " is a device name Windows reserves).");
        }
    }

    /// <summary>Structural normalization only ('/' separators, '.'/'..' resolution); no character checks.</summary>
    public static string Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "/";
        }
        path = path.Replace('\\', '/').Trim();
        if (!path.StartsWith('/'))
        {
            path = "/" + path;
        }
        while (path.Contains("//", StringComparison.Ordinal))
        {
            path = path.Replace("//", "/", StringComparison.Ordinal);
        }
        if (path.Length > 1)
        {
            path = path.TrimEnd('/');
        }
        string[] array = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        Stack<string> stack = new Stack<string>();
        string[] array2 = array;
        foreach (string text in array2)
        {
            if (text == ".")
            {
                continue;
            }
            if (text == "..")
            {
                if (stack.Count > 0)
                {
                    stack.Pop();
                }
                continue;
            }
            stack.Push(text);
        }
        string text2 = string.Join('/', stack.Reverse());
        if (text2.Length != 0)
        {
            return "/" + text2;
        }
        return "/";
    }

    public static string NameOf(string? path)
    {
        path = Normalize(path);
        if (path == "/")
        {
            return "/";
        }
        int num = path.LastIndexOf('/');
        string text = path;
        int num2 = num + 1;
        return text.Substring(num2, text.Length - num2);
    }

    public static string ParentOf(string? path)
    {
        path = Normalize(path);
        if (path == "/")
        {
            return "/";
        }
        int num = path.LastIndexOf('/');
        if (num <= 0)
        {
            return "/";
        }
        return path.Substring(0, num);
    }

    public static bool IsChildOf(string? candidate, string? parent)
    {
        candidate = Normalize(candidate);
        parent = Normalize(parent);
        if (parent == "/")
        {
            return candidate != "/";
        }
        return candidate.StartsWith(parent + "/", StringComparison.Ordinal);
    }
}
