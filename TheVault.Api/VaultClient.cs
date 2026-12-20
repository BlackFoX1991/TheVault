namespace TheVault.Api;

public sealed class VaultClient : IVaultClient
{
    private readonly VaultService _service = new VaultService(cacheCredentials: true);

    public VaultClient(VaultConnectionOptions connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrWhiteSpace(connection.VaultPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(connection.VaultPassword);

        Connection = connection;
    }

    /// <summary>Zeroes the cached vault key and releases the cached private key.</summary>
    public void Dispose()
    {
        _service.Dispose();
    }

    public VaultConnectionOptions Connection { get; }

    public VaultOverview GetOverview()
    {
        return _service.GetOverview(BuildCli("info"));
    }

    public Task<VaultOverview> GetOverviewAsync(CancellationToken cancellationToken = default)
    {
        return _service.GetOverviewAsync(BuildCli("info"), cancellationToken);
    }

    public VaultSessionInfo GetSessionInfo()
    {
        return _service.GetSessionInfo(BuildCli("info"));
    }

    public Task<VaultSessionInfo> GetSessionInfoAsync(CancellationToken cancellationToken = default)
    {
        return _service.GetSessionInfoAsync(BuildCli("info"), cancellationToken);
    }

    public string GetPreferredStartDirectory()
    {
        return _service.GetPreferredStartDirectory(BuildCli("info"));
    }

    public Task<string> GetPreferredStartDirectoryAsync(CancellationToken cancellationToken = default)
    {
        return _service.GetPreferredStartDirectoryAsync(BuildCli("info"), cancellationToken);
    }

    public bool CanEnterDirectory(string vpath)
    {
        return _service.CanEnterDirectory(BuildCli("ls"), vpath);
    }

    public Task<bool> CanEnterDirectoryAsync(string vpath, CancellationToken cancellationToken = default)
    {
        return _service.CanEnterDirectoryAsync(BuildCli("ls"), vpath, cancellationToken);
    }

    public VaultDirectoryView BrowseDirectory(string vpath = "/")
    {
        return _service.BrowseDirectory(BuildCli("ls", ("vpath", vpath)));
    }

    public Task<VaultDirectoryView> BrowseDirectoryAsync(string vpath = "/", CancellationToken cancellationToken = default)
    {
        return _service.BrowseDirectoryAsync(BuildCli("ls", ("vpath", vpath)), cancellationToken);
    }

    public Task<VaultDirectoryStats> GetDirectoryStatsAsync(string vpath = "/", CancellationToken cancellationToken = default)
    {
        return _service.ComputeDirectoryStatsAsync(BuildCli("ls", ("vpath", vpath)), cancellationToken);
    }

    public Task<IReadOnlyDictionary<string, VaultDirectoryStats>> GetChildDirectoryStatsAsync(string vpath = "/", CancellationToken cancellationToken = default)
    {
        return _service.ComputeChildDirectoryStatsAsync(BuildCli("ls", ("vpath", vpath)), cancellationToken);
    }

    public VaultTreeNode GetTree(string vpath = "/")
    {
        return BuildTree(VfsPath.Normalize(vpath));
    }

    public Task<VaultTreeNode> GetTreeAsync(string vpath = "/", CancellationToken cancellationToken = default)
    {
        return BuildTreeAsync(VfsPath.Normalize(vpath), cancellationToken);
    }

    public Task<VaultSnapshot> GetSnapshotAsync(string vpath = "/", CancellationToken cancellationToken = default)
    {
        return _service.GetSnapshotAsync(BuildCli("ls", ("vpath", VfsPath.Normalize(vpath))), cancellationToken);
    }

    public VaultNodeDetails GetNodeDetails(string vpath)
    {
        return _service.GetNodeDetails(BuildCli("info", ("vpath", vpath)));
    }

    public Task<VaultNodeDetails> GetNodeDetailsAsync(string vpath, CancellationToken cancellationToken = default)
    {
        return _service.GetNodeDetailsAsync(BuildCli("info", ("vpath", vpath)), cancellationToken);
    }

    public VaultFileContent ReadFileContent(string vpath)
    {
        return _service.ReadFileContent(BuildCli("cat", ("vpath", vpath)));
    }

    public Task<VaultFileContent> ReadFileContentAsync(string vpath, CancellationToken cancellationToken = default)
    {
        return _service.ReadFileContentAsync(BuildCli("cat", ("vpath", vpath)), cancellationToken);
    }

    public byte[] ReadFileBytes(string vpath)
    {
        return _service.ReadFileBytes(BuildCli("cat", ("vpath", vpath)));
    }

    public Task<byte[]> ReadFileBytesAsync(string vpath, CancellationToken cancellationToken = default)
    {
        return _service.ReadFileBytesAsync(BuildCli("cat", ("vpath", vpath)), cancellationToken);
    }

    public Task<byte[]> ReadFileBytesAsync(string vpath, CancellationToken cancellationToken, int? maxDegreeOfParallelism) =>
        _service.ReadFileBytesAsync(BuildCli("cat", ("vpath", vpath)), cancellationToken, maxDegreeOfParallelism);

    public Task<byte[]> ReadFileBytesAsync(string vpath, VaultExecutionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return _service.ReadFileBytesAsync(BuildCli("cat", ("vpath", vpath), Unverified(options)), options.CancellationToken, options.MaxDegreeOfParallelism);
    }

    public Task<VaultFileContent> ReadFileContentAsync(string vpath, VaultExecutionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return _service.ReadFileContentAsync(BuildCli("cat", ("vpath", vpath), Unverified(options)), options.CancellationToken);
    }

    /// <summary>The command-line form of <see cref="VaultExecutionOptions.AllowUnverifiedContent"/>.</summary>
    private static (string Key, string? Value) Unverified(VaultExecutionOptions? options) =>
        ("allow-unverified", options?.AllowUnverifiedContent == true ? "true" : null);

    public IReadOnlyList<VaultUserView> GetUsers()
    {
        return _service.GetUsersView(BuildCli("users"));
    }

    public Task<IReadOnlyList<VaultUserView>> GetUsersAsync(CancellationToken cancellationToken = default)
    {
        return GetUsersInternalAsync(cancellationToken);
    }

    public VaultNodeDetails CreateDirectory(string vpath, VaultExecutionOptions? options = null)
    {
        string normalizedPath = VfsPath.Normalize(vpath);
        ConsoleCapture.Capture(() => _service.MakeDirectory(BuildCli("mkdir", ("vpath", normalizedPath)), options));
        return GetNodeDetails(normalizedPath);
    }

    public Task<VaultNodeDetails> CreateDirectoryAsync(string vpath, VaultExecutionOptions? options = null)
    {
        return CreateDirectoryInternalAsync(vpath, options);
    }

    public ImportResult Import(string sourcePath, string vpath, VaultExecutionOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);

        string requestedPath = VfsPath.Normalize(vpath);
        (string resolvedPath, IReadOnlyList<string> messages) = ConsoleCapture.Capture(() => _service.ImportFile(BuildCli("import", ("src", sourcePath), ("vpath", requestedPath)), options));
        bool isDirectory = Directory.Exists(Path.GetFullPath(Environment.ExpandEnvironmentVariables(sourcePath)));
        VaultNodeDetails importedNode = GetNodeDetails(resolvedPath);
        return new ImportResult(sourcePath, requestedPath, resolvedPath, isDirectory, importedNode, messages);
    }

    public Task<ImportResult> ImportAsync(string sourcePath, string vpath, VaultExecutionOptions? options = null)
    {
        return ImportInternalAsync(sourcePath, vpath, options);
    }

    public Task ImportManyAsync(IReadOnlyList<string> sourcePaths, string vpath, VaultExecutionOptions? options = null)
    {
        return ImportManyInternalAsync(sourcePaths, vpath, options);
    }

    public VaultNodeDetails WriteText(string vpath, string text, VaultExecutionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        return WriteBytes(vpath, Encoding.UTF8.GetBytes(text), options);
    }

    public Task<VaultNodeDetails> WriteTextAsync(string vpath, string text, VaultExecutionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        return WriteBytesAsync(vpath, Encoding.UTF8.GetBytes(text), options);
    }

    public VaultNodeDetails WriteBytes(string vpath, byte[] content, VaultExecutionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(content);

        string normalizedPath = VfsPath.Normalize(vpath);
        ConsoleCapture.Capture(() => _service.WriteFileBytes(BuildCli("write", ("vpath", normalizedPath)), content, options));
        return GetNodeDetails(normalizedPath);
    }

    public Task<VaultNodeDetails> WriteBytesAsync(string vpath, byte[] content, VaultExecutionOptions? options = null)
    {
        return WriteBytesInternalAsync(vpath, content, options);
    }

    public VaultNodeDetails WriteFromFile(string vpath, string sourcePath, VaultExecutionOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);

        string normalizedPath = VfsPath.Normalize(vpath);
        ConsoleCapture.Capture(() => _service.WriteFile(BuildCli("write", ("vpath", normalizedPath), ("src", sourcePath)), options));
        return GetNodeDetails(normalizedPath);
    }

    public Task<VaultNodeDetails> WriteFromFileAsync(string vpath, string sourcePath, VaultExecutionOptions? options = null)
    {
        return WriteFromFileInternalAsync(vpath, sourcePath, options);
    }

    public FileExportResult ExportFile(string vpath, string outputPath, VaultExecutionOptions? options = null)
    {
        string normalizedPath = VfsPath.Normalize(vpath);
        IReadOnlyList<string> messages = ConsoleCapture.Capture(() => _service.ExportFile(BuildCli("export", ("vpath", normalizedPath), ("out", outputPath)), options));
        return new FileExportResult(normalizedPath, Path.GetFullPath(Environment.ExpandEnvironmentVariables(outputPath)), messages);
    }

    public Task<FileExportResult> ExportFileAsync(string vpath, string outputPath, VaultExecutionOptions? options = null)
    {
        return ExportFileInternalAsync(vpath, outputPath, options);
    }

    public Task ExportManyAsync(IReadOnlyList<VaultExportRequest> requests, VaultExecutionOptions? options = null)
    {
        return ExportManyInternalAsync(requests, options);
    }

    public Task<IReadOnlyList<VaultChangeResult>> ApplyChangesAsync(IReadOnlyList<VaultChange> changes, VaultExecutionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(changes);
        return _service.ApplyChangesAsync(BuildCli("apply"), changes, options);
    }

    public Task<VaultFileHistoryView> GetHistoryAsync(string vpath, CancellationToken cancellationToken = default) =>
        _service.GetHistoryAsync(BuildCli("history", ("vpath", VfsPath.Normalize(vpath))), cancellationToken);

    public async Task ExportVersionAsync(string vpath, int version, string outputPath, VaultExecutionOptions? options = null) =>
        await ConsoleCapture.CaptureAsync(() => _service.ExportVersionAsync(BuildCli("export", ("vpath", VfsPath.Normalize(vpath)),
            ("version", version.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("out", outputPath)), options));

    public Task ExportVersionToStreamAsync(string vpath, int version, Stream destination, VaultExecutionOptions? options = null) =>
        _service.ExportVersionToStreamAsync(BuildCli("export", ("vpath", VfsPath.Normalize(vpath)),
            ("version", version.ToString(System.Globalization.CultureInfo.InvariantCulture))), destination, options);

    public async Task RestoreVersionAsync(string vpath, int version, VaultExecutionOptions? options = null) =>
        await ConsoleCapture.CaptureAsync(() => _service.RestoreVersionAsync(BuildCli("restore-version", ("vpath", VfsPath.Normalize(vpath)),
            ("version", version.ToString(System.Globalization.CultureInfo.InvariantCulture))), options));

    public async Task DeleteVersionAsync(string vpath, int version, VaultExecutionOptions? options = null) =>
        await ConsoleCapture.CaptureAsync(() => _service.DeleteVersionAsync(BuildCli("delete-version", ("vpath", VfsPath.Normalize(vpath)),
            ("version", version.ToString(System.Globalization.CultureInfo.InvariantCulture))), options));

    public Task<VaultJournalView> GetJournalAsync(VaultJournalQuery? query = null, CancellationToken cancellationToken = default) =>
        _service.GetJournalAsync(BuildCli("log"), query, cancellationToken);

    public async Task DeletePermanentlyAsync(string vpath, VaultExecutionOptions? options = null) =>
        await ConsoleCapture.CaptureAsync(() => _service.DeleteAsync(BuildCli("delete", ("vpath", VfsPath.Normalize(vpath)), ("permanent", "true")), options));

    public Task<IReadOnlyList<VaultTrashEntry>> GetTrashAsync(CancellationToken cancellationToken = default) =>
        _service.GetTrashAsync(BuildCli("trash"), cancellationToken);

    public async Task<string> RestoreFromTrashAsync(string id, string? targetFolder = null, CancellationToken cancellationToken = default) =>
        (await ConsoleCapture.CaptureAsync(() => _service.RestoreFromTrashAsync(
            BuildCli("trash-restore", ("id", id), ("to", targetFolder is null ? null : VfsPath.Normalize(targetFolder))), cancellationToken))).Result;

    public async Task PurgeFromTrashAsync(string id, CancellationToken cancellationToken = default) =>
        await ConsoleCapture.CaptureAsync(() => _service.PurgeFromTrashAsync(BuildCli("trash-purge", ("id", id)), cancellationToken));

    public async Task EmptyTrashAsync(CancellationToken cancellationToken = default) =>
        await ConsoleCapture.CaptureAsync(() => _service.EmptyTrashAsync(BuildCli("trash-empty"), cancellationToken));

    public Task<VaultRetentionStatus> GetRetentionAsync(CancellationToken cancellationToken = default) =>
        _service.GetRetentionAsync(BuildCli("retention"), cancellationToken);

    public async Task SetRetentionAsync(VaultRetentionPolicy policy, CancellationToken cancellationToken = default) =>
        await ConsoleCapture.CaptureAsync(() => _service.SetRetentionAsync(BuildCli("retention"), policy, cancellationToken));

    public async Task<VaultObjectUpgradeResult> UpgradeObjectsAsync(VaultExecutionOptions? options = null) =>
        (await ConsoleCapture.CaptureAsync(() => _service.UpgradeObjectsAsync(BuildCli("upgrade-objects"), options))).Result;

    public async Task<VaultSignatureResult> SignPermissionsAsync(VaultExecutionOptions? options = null) =>
        (await ConsoleCapture.CaptureAsync(() => _service.SignPermissionsAsync(BuildCli("sign-permissions"), options))).Result;

    public async Task<VaultSignatureResult> ConfirmContentAsync(string vpath, VaultExecutionOptions? options = null) =>
        (await ConsoleCapture.CaptureAsync(() => _service.ConfirmAsync(BuildCli("confirm", ("vpath", VfsPath.Normalize(vpath))), options))).Result;

    public Task ExportToStreamAsync(string vpath, Stream destination, VaultExecutionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(destination);
        return _service.ExportToStreamAsync(BuildCli("export", ("vpath", VfsPath.Normalize(vpath))), destination, options);
    }

    public VaultNodeDetails Copy(string from, string to, VaultExecutionOptions? options = null)
    {
        string normalizedTarget = VfsPath.Normalize(to);
        ConsoleCapture.Capture(() => _service.Copy(BuildCli("copy", ("from", from), ("to", normalizedTarget)), options));
        return GetNodeDetails(normalizedTarget);
    }

    public Task<VaultNodeDetails> CopyAsync(string from, string to, VaultExecutionOptions? options = null)
    {
        return CopyInternalAsync(from, to, options);
    }

    public async Task CopyManyAsync(IReadOnlyList<VaultCopyRequest> requests, VaultExecutionOptions? options = null) =>
        await ConsoleCapture.CaptureAsync(() => _service.CopyManyAsync(BuildCli("copy"), requests, options));

    public VaultNodeDetails Move(string from, string to, VaultExecutionOptions? options = null)
    {
        string normalizedTarget = VfsPath.Normalize(to);
        ConsoleCapture.Capture(() => _service.Move(BuildCli("move", ("from", from), ("to", normalizedTarget)), options));
        return GetNodeDetails(normalizedTarget);
    }

    public Task<VaultNodeDetails> MoveAsync(string from, string to, VaultExecutionOptions? options = null)
    {
        return MoveInternalAsync(from, to, options);
    }

    public void Delete(string vpath, VaultExecutionOptions? options = null)
    {
        ConsoleCapture.Capture(() => _service.Delete(BuildCli("delete", ("vpath", vpath)), options));
    }

    public Task DeleteAsync(string vpath, VaultExecutionOptions? options = null)
    {
        return DeleteInternalAsync(vpath, options);
    }

    public VaultNodeDetails Grant(string vpath, string userPublicKeyPath, string rights = "read", string? name = null)
    {
        string normalizedPath = VfsPath.Normalize(vpath);
        ConsoleCapture.Capture(() => _service.Grant(BuildCli("grant", ("vpath", normalizedPath), ("user-public", userPublicKeyPath), ("rights", rights), ("name", name))));
        return GetNodeDetails(normalizedPath);
    }

    public Task<VaultNodeDetails> GrantAsync(string vpath, string userPublicKeyPath, string rights = "read", string? name = null, CancellationToken cancellationToken = default)
    {
        return GrantInternalAsync(vpath, userPublicKeyPath, rights, name, cancellationToken);
    }

    public VaultNodeDetails Revoke(string vpath, string user)
    {
        string normalizedPath = VfsPath.Normalize(vpath);
        ConsoleCapture.Capture(() => _service.Revoke(BuildCli("revoke", ("vpath", normalizedPath), ("user", user))));
        return GetNodeDetails(normalizedPath);
    }

    public async Task<VaultNodeDetails> RevokeAsync(string vpath, string user, CancellationToken cancellationToken = default)
    {
        string normalizedPath = VfsPath.Normalize(vpath);
        await ConsoleCapture.CaptureAsync(() => _service.RevokeAsync(BuildCli("revoke", ("vpath", normalizedPath), ("user", user)), cancellationToken));
        return await GetNodeDetailsAsync(normalizedPath, cancellationToken);
    }

    public IReadOnlyList<string> Verify()
    {
        return ConsoleCapture.Capture(() => _service.Verify(BuildCli("verify")));
    }

    public Task<IReadOnlyList<string>> VerifyAsync(CancellationToken cancellationToken = default)
    {
        return ConsoleCapture.CaptureAsync(() => _service.VerifyAsync(BuildCli("verify"), cancellationToken));
    }

    public Task<IReadOnlyList<string>> VerifyAsync(CancellationToken cancellationToken, int? maxDegreeOfParallelism) =>
        ConsoleCapture.CaptureAsync(() => _service.VerifyAsync(BuildCli("verify"), cancellationToken, maxDegreeOfParallelism));

    public async Task<VaultVerificationReport> VerifyReportAsync(CancellationToken cancellationToken = default, int? maxDegreeOfParallelism = null)
    {
        (VaultVerificationReport report, IReadOnlyList<string> messages) = await ConsoleCapture.CaptureAsync(
            () => _service.VerifyReportAsync(BuildCli("verify"), cancellationToken, maxDegreeOfParallelism));
        return report with { Messages = messages };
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

    private async Task<IReadOnlyList<VaultUserView>> GetUsersInternalAsync(CancellationToken cancellationToken)
    {
        return await _service.GetUsersViewAsync(BuildCli("users"), cancellationToken);
    }

    private async Task<VaultNodeDetails> CreateDirectoryInternalAsync(string vpath, VaultExecutionOptions? options)
    {
        string normalizedPath = VfsPath.Normalize(vpath);
        await ConsoleCapture.CaptureAsync(() => _service.MakeDirectoryAsync(BuildCli("mkdir", ("vpath", normalizedPath)), options));
        return await GetNodeDetailsAsync(normalizedPath, GetCancellationToken(options));
    }

    private async Task<ImportResult> ImportInternalAsync(string sourcePath, string vpath, VaultExecutionOptions? options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);

        string requestedPath = VfsPath.Normalize(vpath);
        (string resolvedPath, IReadOnlyList<string> messages) = await ConsoleCapture.CaptureAsync(() => _service.ImportFileAsync(BuildCli("import", ("src", sourcePath), ("vpath", requestedPath)), options));
        bool isDirectory = Directory.Exists(Path.GetFullPath(Environment.ExpandEnvironmentVariables(sourcePath)));
        VaultNodeDetails importedNode = await GetNodeDetailsAsync(resolvedPath, GetCancellationToken(options));
        return new ImportResult(sourcePath, requestedPath, resolvedPath, isDirectory, importedNode, messages);
    }

    private async Task ImportManyInternalAsync(IReadOnlyList<string> sourcePaths, string vpath, VaultExecutionOptions? options)
    {
        ArgumentNullException.ThrowIfNull(sourcePaths);

        string requestedPath = VfsPath.Normalize(vpath);
        await _service.ImportManyAsync(BuildCli("import", ("vpath", requestedPath)), sourcePaths, options);
    }

    private async Task<VaultNodeDetails> WriteBytesInternalAsync(string vpath, byte[] content, VaultExecutionOptions? options)
    {
        ArgumentNullException.ThrowIfNull(content);

        string normalizedPath = VfsPath.Normalize(vpath);
        await ConsoleCapture.CaptureAsync(() => _service.WriteFileBytesAsync(BuildCli("write", ("vpath", normalizedPath)), content, options));
        return await GetNodeDetailsAsync(normalizedPath, GetCancellationToken(options));
    }

    public async Task WriteEditedBytesAsync(string vpath, byte[] content, byte[]? expectedSha256, VaultExecutionOptions? options = null)
    {
        string normalized = VfsPath.Normalize(vpath);
        await ConsoleCapture.CaptureAsync(() => _service.WriteEditedFileBytesAsync(BuildCli("write", ("vpath", normalized)),
            content, expectedSha256, options));
    }

    private async Task<VaultNodeDetails> WriteFromFileInternalAsync(string vpath, string sourcePath, VaultExecutionOptions? options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);

        string normalizedPath = VfsPath.Normalize(vpath);
        await ConsoleCapture.CaptureAsync(() => _service.WriteFileAsync(BuildCli("write", ("vpath", normalizedPath), ("src", sourcePath)), options));
        return await GetNodeDetailsAsync(normalizedPath, GetCancellationToken(options));
    }

    private async Task<FileExportResult> ExportFileInternalAsync(string vpath, string outputPath, VaultExecutionOptions? options)
    {
        string normalizedPath = VfsPath.Normalize(vpath);
        IReadOnlyList<string> messages = await ConsoleCapture.CaptureAsync(() => _service.ExportFileAsync(BuildCli("export", ("vpath", normalizedPath), ("out", outputPath)), options));
        return new FileExportResult(normalizedPath, Path.GetFullPath(Environment.ExpandEnvironmentVariables(outputPath)), messages);
    }

    private async Task ExportManyInternalAsync(IReadOnlyList<VaultExportRequest> requests, VaultExecutionOptions? options)
    {
        ArgumentNullException.ThrowIfNull(requests);

        await _service.ExportManyAsync(BuildCli("export"), requests, options);
    }

    private async Task<VaultNodeDetails> CopyInternalAsync(string from, string to, VaultExecutionOptions? options)
    {
        string normalizedTarget = VfsPath.Normalize(to);
        await ConsoleCapture.CaptureAsync(() => _service.CopyAsync(BuildCli("copy", ("from", from), ("to", normalizedTarget)), options));
        return await GetNodeDetailsAsync(normalizedTarget, GetCancellationToken(options));
    }

    private async Task<VaultNodeDetails> MoveInternalAsync(string from, string to, VaultExecutionOptions? options)
    {
        string normalizedTarget = VfsPath.Normalize(to);
        await ConsoleCapture.CaptureAsync(() => _service.MoveAsync(BuildCli("move", ("from", from), ("to", normalizedTarget)), options));
        return await GetNodeDetailsAsync(normalizedTarget, GetCancellationToken(options));
    }

    private async Task DeleteInternalAsync(string vpath, VaultExecutionOptions? options)
    {
        await ConsoleCapture.CaptureAsync(() => _service.DeleteAsync(BuildCli("delete", ("vpath", vpath)), options));
    }

    private async Task<VaultNodeDetails> GrantInternalAsync(string vpath, string userPublicKeyPath, string rights, string? name, CancellationToken cancellationToken)
    {
        string normalizedPath = VfsPath.Normalize(vpath);
        await ConsoleCapture.CaptureAsync(() => _service.GrantAsync(BuildCli("grant", ("vpath", normalizedPath), ("user-public", userPublicKeyPath), ("rights", rights), ("name", name)), cancellationToken));
        return await GetNodeDetailsAsync(normalizedPath, cancellationToken);
    }

    private async Task<VaultTreeNode> BuildTreeAsync(string path, CancellationToken cancellationToken)
    {
        VaultNodeDetails node = await GetNodeDetailsAsync(path, cancellationToken);
        if (node.Type != "dir")
        {
            return new VaultTreeNode(node.Path, node.Name, node.Type, node.Size, node.ModifiedUtc, Array.Empty<VaultTreeNode>());
        }

        List<VaultTreeNode> children = new List<VaultTreeNode>();
        VaultDirectoryView directory = await BrowseDirectoryAsync(path, cancellationToken);
        foreach (VaultEntryView entry in directory.Entries)
        {
            if (entry.Type == "dir")
            {
                children.Add(await BuildTreeAsync(entry.Path, cancellationToken));
            }
            else
            {
                children.Add(new VaultTreeNode(entry.Path, entry.Name, entry.Type, entry.Size, entry.ModifiedUtc, Array.Empty<VaultTreeNode>()));
            }
        }

        return new VaultTreeNode(node.Path, node.Name, node.Type, node.Size, node.ModifiedUtc, children);
    }

    private static CancellationToken GetCancellationToken(VaultExecutionOptions? options)
    {
        return options?.CancellationToken ?? CancellationToken.None;
    }
}
