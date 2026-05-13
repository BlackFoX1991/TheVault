namespace TheVault.WinForms;

public static class VaultPathUtility
{
    public static string Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "/";
        }

        string normalized = path.Trim().Replace('\\', '/');
        if (!normalized.StartsWith("/", StringComparison.Ordinal))
        {
            normalized = "/" + normalized;
        }

        while (normalized.Contains("//", StringComparison.Ordinal))
        {
            normalized = normalized.Replace("//", "/", StringComparison.Ordinal);
        }

        if (normalized.Length > 1)
        {
            normalized = normalized.TrimEnd('/');
        }

        return string.IsNullOrWhiteSpace(normalized) ? "/" : normalized;
    }

    public static string Combine(string parentPath, string childName)
    {
        string normalizedParent = Normalize(parentPath);
        string normalizedChild = (childName ?? string.Empty).Trim().Replace('\\', '/').Trim('/');
        if (normalizedChild.Length == 0)
        {
            return normalizedParent;
        }

        return normalizedParent == "/"
            ? "/" + normalizedChild
            : normalizedParent + "/" + normalizedChild;
    }

    public static string Resolve(string currentDirectory, string inputPath)
    {
        string trimmed = (inputPath ?? string.Empty).Trim();
        return trimmed.StartsWith("/", StringComparison.Ordinal)
            ? Normalize(trimmed)
            : Combine(currentDirectory, trimmed);
    }

    public static string GetName(string path)
    {
        string normalized = Normalize(path);
        if (normalized == "/")
        {
            return "Vault";
        }

        int separatorIndex = normalized.LastIndexOf('/');
        return separatorIndex >= 0 ? normalized[(separatorIndex + 1)..] : normalized;
    }

    public static string GetParent(string path)
    {
        string normalized = Normalize(path);
        if (normalized == "/")
        {
            return "/";
        }

        int separatorIndex = normalized.LastIndexOf('/');
        if (separatorIndex <= 0)
        {
            return "/";
        }

        return normalized[..separatorIndex];
    }

    public static bool IsDescendantOrSelf(string rootPath, string targetPath)
    {
        string normalizedRoot = Normalize(rootPath);
        string normalizedTarget = Normalize(targetPath);
        return normalizedRoot == "/"
            || normalizedTarget.Equals(normalizedRoot, StringComparison.Ordinal)
            || normalizedTarget.StartsWith(normalizedRoot + "/", StringComparison.Ordinal);
    }

    public static IReadOnlyList<string> GetChain(string rootPath, string targetPath)
    {
        string normalizedRoot = Normalize(rootPath);
        string normalizedTarget = Normalize(targetPath);
        if (!IsDescendantOrSelf(normalizedRoot, normalizedTarget))
        {
            return new[] { normalizedRoot };
        }

        if (normalizedRoot == normalizedTarget)
        {
            return new[] { normalizedRoot };
        }

        List<string> chain = new() { normalizedRoot };
        string relativePath = normalizedRoot == "/"
            ? normalizedTarget.Trim('/')
            : normalizedTarget[normalizedRoot.Length..].Trim('/');

        foreach (string segment in relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            chain.Add(Combine(chain[^1], segment));
        }

        return chain;
    }

    public static string GetDisplayPath(string path)
    {
        string normalized = Normalize(path);
        return normalized == "/" ? "/ (Vault Root)" : normalized;
    }
}
