using System.Text.RegularExpressions;

namespace TheVault.Api.Workspace;

/// <summary>
/// Which names a workspace neither fills from the vault nor sends back: build output, IDE caches, editor
/// swap files. A pattern ending in <c>/</c> matches a folder of that name at any depth (and everything
/// inside it); any other pattern matches a file or folder name at any depth, with <c>*</c> and <c>?</c>
/// as wildcards. Names are compared without case.
/// </summary>
public sealed class WorkspaceIgnore
{
    public static IReadOnlyList<string> Defaults { get; } =
        [".vs/", "bin/", "obj/", "node_modules/", "*.tmp", "~$*", "*.swp", "Thumbs.db", "desktop.ini"];

    private readonly List<(Regex Pattern, bool FolderOnly)> _rules = new();

    public WorkspaceIgnore(IEnumerable<string> patterns)
    {
        foreach (string raw in patterns)
        {
            string pattern = raw.Trim();
            if (pattern.Length == 0 || pattern.StartsWith('#'))
                continue;
            bool folderOnly = pattern.EndsWith('/') || pattern.EndsWith('\\');
            pattern = pattern.TrimEnd('/', '\\');
            if (pattern.Length == 0)
                continue;
            string regex = "^" + Regex.Escape(pattern).Replace(@"\*", ".*").Replace(@"\?", ".") + "$";
            _rules.Add((new Regex(regex, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), folderOnly));
        }
    }

    public bool IsIgnored(string name, bool isDirectory) =>
        _rules.Any(rule => (isDirectory || !rule.FolderOnly) && rule.Pattern.IsMatch(name));
}
