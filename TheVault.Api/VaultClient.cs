namespace TheVault.Api;

public sealed class VaultClient : IVaultClient
{
    private readonly VaultService _service = new VaultService();

    public VaultClient(VaultConnectionOptions connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrWhiteSpace(connection.VaultPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(connection.VaultPassword);

        Connection = connection;
    }

    public VaultConnectionOptions Connection { get; }

    public VaultOverview GetOverview()
    {
        return _service.GetOverview(BuildCli("info"));
    }

    public VaultSessionInfo GetSessionInfo()
    {
        return _service.GetSessionInfo(BuildCli("info"));
    }

    public string GetPreferredStartDirectory()
    {
        return _service.GetPreferredStartDirectory(BuildCli("info"));
    }

    public bool CanEnterDirectory(string vpath)
    {
        return _service.CanEnterDirectory(BuildCli("ls"), vpath);
    }

    public VaultDirectoryView BrowseDirectory(string vpath = "/")
    {
        return _service.BrowseDirectory(BuildCli("ls", ("vpath", vpath)));
    }

    public VaultTreeNode GetTree(string vpath = "/")
    {
        return BuildTree(VfsPath.Normalize(vpath));
    }

    public VaultNodeDetails GetNodeDetails(string vpath)
    {
        return _service.GetNodeDetails(BuildCli("info", ("vpath", vpath)));
    }

    public VaultFileContent ReadFileContent(string vpath)
    {
        return _service.ReadFileContent(BuildCli("cat", ("vpath", vpath)));
    }

    public byte[] ReadFileBytes(string vpath)
    {
        return _service.ReadFileBytes(BuildCli("cat", ("vpath", vpath)));
    }

    public IReadOnlyList<VaultUserView> GetUsers()
    {
        return _service.GetUsersView(BuildCli("users"));
    }

    public VaultNodeDetails CreateDirectory(string vpath)
    {
        string normalizedPath = VfsPath.Normalize(vpath);
        ConsoleCapture.Capture(() => _service.MakeDirectory(BuildCli("mkdir", ("vpath", normalizedPath))));
        return GetNodeDetails(normalizedPath);
    }

    public ImportResult Import(string sourcePath, string vpath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);

        string requestedPath = VfsPath.Normalize(vpath);
        IReadOnlyList<string> messages = ConsoleCapture.Capture(() => _service.ImportFile(BuildCli("import", ("src", sourcePath), ("vpath", requestedPath))));
        string resolvedPath = ParseResolvedImportPath(messages, requestedPath);
        bool isDirectory = Directory.Exists(Path.GetFullPath(Environment.ExpandEnvironmentVariables(sourcePath)));
        VaultNodeDetails importedNode = GetNodeDetails(resolvedPath);
        return new ImportResult(sourcePath, requestedPath, resolvedPath, isDirectory, importedNode, messages);
    }

    public VaultNodeDetails WriteText(string vpath, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return WriteBytes(vpath, Encoding.UTF8.GetBytes(text));
    }

    public VaultNodeDetails WriteBytes(string vpath, byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);

        string normalizedPath = VfsPath.Normalize(vpath);
        ConsoleCapture.Capture(() => _service.WriteFileBytes(BuildCli("write", ("vpath", normalizedPath)), content));
        return GetNodeDetails(normalizedPath);
    }

    public VaultNodeDetails WriteFromFile(string vpath, string sourcePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);

        string normalizedPath = VfsPath.Normalize(vpath);
        ConsoleCapture.Capture(() => _service.WriteFile(BuildCli("write", ("vpath", normalizedPath), ("src", sourcePath))));
        return GetNodeDetails(normalizedPath);
    }

    public FileExportResult ExportFile(string vpath, string outputPath)
    {
        string normalizedPath = VfsPath.Normalize(vpath);
        IReadOnlyList<string> messages = ConsoleCapture.Capture(() => _service.ExportFile(BuildCli("export", ("vpath", normalizedPath), ("out", outputPath))));
        return new FileExportResult(normalizedPath, Path.GetFullPath(Environment.ExpandEnvironmentVariables(outputPath)), messages);
    }

    public VaultNodeDetails Copy(string from, string to)
    {
        string normalizedTarget = VfsPath.Normalize(to);
        ConsoleCapture.Capture(() => _service.Copy(BuildCli("copy", ("from", from), ("to", normalizedTarget))));
        return GetNodeDetails(normalizedTarget);
    }

    public VaultNodeDetails Move(string from, string to)
    {
        string normalizedTarget = VfsPath.Normalize(to);
        ConsoleCapture.Capture(() => _service.Move(BuildCli("move", ("from", from), ("to", normalizedTarget))));
        return GetNodeDetails(normalizedTarget);
    }

    public void Delete(string vpath)
    {
        ConsoleCapture.Capture(() => _service.Delete(BuildCli("delete", ("vpath", vpath))));
    }

    public VaultNodeDetails Grant(string vpath, string userPublicKeyPath, string rights = "read", string? name = null)
    {
        string normalizedPath = VfsPath.Normalize(vpath);
        ConsoleCapture.Capture(() => _service.Grant(BuildCli("grant", ("vpath", normalizedPath), ("user-public", userPublicKeyPath), ("rights", rights), ("name", name))));
        return GetNodeDetails(normalizedPath);
    }

    private CommandLine BuildCli(string command, params (string Key, string? Value)[] options)
    {
        return VaultCommandLineFactory.ForConnection(Connection, command, options);
    }

    private VaultTreeNode BuildTree(string path)
    {
        VaultNodeDetails node = GetNodeDetails(path);
        if (node.Type != "dir")
        {
            return new VaultTreeNode(node.Path, node.Name, node.Type, node.Size, node.ModifiedUtc, Array.Empty<VaultTreeNode>());
        }

        List<VaultTreeNode> children = new List<VaultTreeNode>();
        VaultDirectoryView directory = BrowseDirectory(path);
        foreach (VaultEntryView entry in directory.Entries)
        {
            if (entry.Type == "dir")
            {
                children.Add(BuildTree(entry.Path));
            }
            else
            {
                children.Add(new VaultTreeNode(entry.Path, entry.Name, entry.Type, entry.Size, entry.ModifiedUtc, Array.Empty<VaultTreeNode>()));
            }
        }

        return new VaultTreeNode(node.Path, node.Name, node.Type, node.Size, node.ModifiedUtc, children);
    }

    private static string ParseResolvedImportPath(IReadOnlyList<string> messages, string fallbackPath)
    {
        foreach (string message in messages)
        {
            int arrowIndex = message.LastIndexOf(" -> ", StringComparison.Ordinal);
            if (arrowIndex < 0)
            {
                continue;
            }

            string remainder = message.Substring(arrowIndex + 4).Trim();
            int statsIndex = remainder.IndexOf(" (directories:", StringComparison.Ordinal);
            if (statsIndex >= 0)
            {
                remainder = remainder.Substring(0, statsIndex).Trim();
            }

            if (!string.IsNullOrWhiteSpace(remainder))
            {
                return VfsPath.Normalize(remainder);
            }
        }

        return fallbackPath;
    }
}
