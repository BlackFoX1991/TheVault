namespace TheVault.Vfs;

public static class VfsPath
{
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
            if (text.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                throw new ArgumentException("Invalid virtual path segment: " + text);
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
