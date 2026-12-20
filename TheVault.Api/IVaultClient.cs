namespace TheVault.Api;

/// <summary>
/// A session on one vault. The client derives the vault key and decrypts the private key once and reuses
/// them for its later calls; <see cref="IDisposable.Dispose"/> zeroes and releases them, so dispose the
/// client when the session ends.
/// </summary>
public interface IVaultClient : IDisposable
{
    VaultConnectionOptions Connection { get; }

    VaultOverview GetOverview();
    Task<VaultOverview> GetOverviewAsync(CancellationToken cancellationToken = default);
    VaultSessionInfo GetSessionInfo();
    Task<VaultSessionInfo> GetSessionInfoAsync(CancellationToken cancellationToken = default);
    string GetPreferredStartDirectory();
    Task<string> GetPreferredStartDirectoryAsync(CancellationToken cancellationToken = default);
    bool CanEnterDirectory(string vpath);
    Task<bool> CanEnterDirectoryAsync(string vpath, CancellationToken cancellationToken = default);
    VaultDirectoryView BrowseDirectory(string vpath = "/");
    Task<VaultDirectoryView> BrowseDirectoryAsync(string vpath = "/", CancellationToken cancellationToken = default);
    Task<VaultDirectoryStats> GetDirectoryStatsAsync(string vpath = "/", CancellationToken cancellationToken = default);
    Task<IReadOnlyDictionary<string, VaultDirectoryStats>> GetChildDirectoryStatsAsync(string vpath = "/", CancellationToken cancellationToken = default);
    VaultTreeNode GetTree(string vpath = "/");
    Task<VaultTreeNode> GetTreeAsync(string vpath = "/", CancellationToken cancellationToken = default);
    /// <summary>The subtree below the directory <paramref name="vpath"/> in one consistent read, with the
    /// caller's rights and a revision per entry. Directories the caller may not list are not descended into.</summary>
    Task<VaultSnapshot> GetSnapshotAsync(string vpath = "/", CancellationToken cancellationToken = default);
    VaultNodeDetails GetNodeDetails(string vpath);
    Task<VaultNodeDetails> GetNodeDetailsAsync(string vpath, CancellationToken cancellationToken = default);
    VaultFileContent ReadFileContent(string vpath);
    Task<VaultFileContent> ReadFileContentAsync(string vpath, CancellationToken cancellationToken = default);
    byte[] ReadFileBytes(string vpath);
    Task<byte[]> ReadFileBytesAsync(string vpath, CancellationToken cancellationToken = default);
    Task<byte[]> ReadFileBytesAsync(string vpath, CancellationToken cancellationToken, int? maxDegreeOfParallelism) =>
        ReadFileBytesAsync(vpath, cancellationToken);
    /// <summary>Like <see cref="ReadFileBytesAsync(string, CancellationToken)"/>; with
    /// <see cref="VaultExecutionOptions.AllowUnverifiedContent"/> also content no valid signature covers.</summary>
    Task<byte[]> ReadFileBytesAsync(string vpath, VaultExecutionOptions options) =>
        ReadFileBytesAsync(vpath, options.CancellationToken, options.MaxDegreeOfParallelism);
    /// <summary>Like <see cref="ReadFileContentAsync(string, CancellationToken)"/>; with
    /// <see cref="VaultExecutionOptions.AllowUnverifiedContent"/> also content no valid signature covers.</summary>
    Task<VaultFileContent> ReadFileContentAsync(string vpath, VaultExecutionOptions options) =>
        ReadFileContentAsync(vpath, options.CancellationToken);
    IReadOnlyList<VaultUserView> GetUsers();
    Task<IReadOnlyList<VaultUserView>> GetUsersAsync(CancellationToken cancellationToken = default);
    VaultNodeDetails CreateDirectory(string vpath, VaultExecutionOptions? options = null);
    Task<VaultNodeDetails> CreateDirectoryAsync(string vpath, VaultExecutionOptions? options = null);
    ImportResult Import(string sourcePath, string vpath, VaultExecutionOptions? options = null);
    Task<ImportResult> ImportAsync(string sourcePath, string vpath, VaultExecutionOptions? options = null);
    Task ImportManyAsync(IReadOnlyList<string> sourcePaths, string vpath, VaultExecutionOptions? options = null);
    VaultNodeDetails WriteText(string vpath, string text, VaultExecutionOptions? options = null);
    Task<VaultNodeDetails> WriteTextAsync(string vpath, string text, VaultExecutionOptions? options = null);
    VaultNodeDetails WriteBytes(string vpath, byte[] content, VaultExecutionOptions? options = null);
    Task<VaultNodeDetails> WriteBytesAsync(string vpath, byte[] content, VaultExecutionOptions? options = null);
    /// <summary>Writes an edited file only if its current bytes match the supplied SHA-256, or creates a new file if the hash is null.</summary>
    Task WriteEditedBytesAsync(string vpath, byte[] content, byte[]? expectedSha256, VaultExecutionOptions? options = null) =>
        throw new NotSupportedException();
    VaultNodeDetails WriteFromFile(string vpath, string sourcePath, VaultExecutionOptions? options = null);
    Task<VaultNodeDetails> WriteFromFileAsync(string vpath, string sourcePath, VaultExecutionOptions? options = null);
    FileExportResult ExportFile(string vpath, string outputPath, VaultExecutionOptions? options = null);
    Task<FileExportResult> ExportFileAsync(string vpath, string outputPath, VaultExecutionOptions? options = null);
    Task ExportManyAsync(IReadOnlyList<VaultExportRequest> requests, VaultExecutionOptions? options = null);
    /// <summary>Decrypts a file into <paramref name="destination"/> without a file on disk; the stream is
    /// left open. Needs the read right, like an export.</summary>
    Task ExportToStreamAsync(string vpath, Stream destination, VaultExecutionOptions? options = null);

    /// <summary>The earlier versions of a file, newest first (number 1 = the version before the current one).</summary>
    Task<VaultFileHistoryView> GetHistoryAsync(string vpath, CancellationToken cancellationToken = default);
    Task ExportVersionAsync(string vpath, int version, string outputPath, VaultExecutionOptions? options = null);
    Task ExportVersionToStreamAsync(string vpath, int version, Stream destination, VaultExecutionOptions? options = null);
    /// <summary>Makes an earlier version current again (the current content becomes an earlier version).</summary>
    Task RestoreVersionAsync(string vpath, int version, VaultExecutionOptions? options = null);
    Task DeleteVersionAsync(string vpath, int version, VaultExecutionOptions? options = null);
    /// <summary>The signed audit journal (newest first), with each entry's signature state and the chain state.</summary>
    Task<VaultJournalView> GetJournalAsync(VaultJournalQuery? query = null, CancellationToken cancellationToken = default);
    /// <summary>Deletes for good, bypassing the trash.</summary>
    Task DeletePermanentlyAsync(string vpath, VaultExecutionOptions? options = null);
    /// <summary>The trash entries the caller may see, newest first.</summary>
    Task<IReadOnlyList<VaultTrashEntry>> GetTrashAsync(CancellationToken cancellationToken = default);
    /// <summary>Puts a trash entry back (into <paramref name="targetFolder"/> or where it came from); returns its path.</summary>
    Task<string> RestoreFromTrashAsync(string id, string? targetFolder = null, CancellationToken cancellationToken = default);
    Task PurgeFromTrashAsync(string id, CancellationToken cancellationToken = default);
    /// <summary>Owner only.</summary>
    Task EmptyTrashAsync(CancellationToken cancellationToken = default);
    /// <summary>How many versions and how long deleted items are kept; only the owner can change it.</summary>
    Task<VaultRetentionStatus> GetRetentionAsync(CancellationToken cancellationToken = default);
    Task SetRetentionAsync(VaultRetentionPolicy policy, CancellationToken cancellationToken = default);
    /// <summary>Owner only. Re-encrypts file objects written before the current object format (which hides
    /// file sizes) in that format: current files, earlier versions and trash items. Keys and versions stay.</summary>
    Task<VaultObjectUpgradeResult> UpgradeObjectsAsync(VaultExecutionOptions? options = null);
    /// <summary>Owner only, once: turns on signed rights and contents for a vault from before them. The owner
    /// signs every grant and confirms every content as it is now, so run it when the vault is in order.</summary>
    Task<VaultSignatureResult> SignPermissionsAsync(VaultExecutionOptions? options = null) => throw new NotSupportedException();
    /// <summary>Confirms the file contents at or below <paramref name="vpath"/> that no valid signature covers
    /// (needs the admin right on them).</summary>
    Task<VaultSignatureResult> ConfirmContentAsync(string vpath, VaultExecutionOptions? options = null) => throw new NotSupportedException();
    /// <summary>Applies a batch of changes with one commit. Changes whose revision, rights or destination do
    /// not fit are reported (Conflict, Denied, Failed) and skipped; the others are applied.</summary>
    Task<IReadOnlyList<VaultChangeResult>> ApplyChangesAsync(IReadOnlyList<VaultChange> changes, VaultExecutionOptions? options = null);
    VaultNodeDetails Copy(string from, string to, VaultExecutionOptions? options = null);
    Task<VaultNodeDetails> CopyAsync(string from, string to, VaultExecutionOptions? options = null);
    async Task CopyManyAsync(IReadOnlyList<VaultCopyRequest> requests, VaultExecutionOptions? options = null)
    {
        foreach (VaultCopyRequest request in requests)
            await CopyAsync(request.SourcePath, request.DestinationPath, options);
    }
    VaultNodeDetails Move(string from, string to, VaultExecutionOptions? options = null);
    Task<VaultNodeDetails> MoveAsync(string from, string to, VaultExecutionOptions? options = null);
    void Delete(string vpath, VaultExecutionOptions? options = null);
    Task DeleteAsync(string vpath, VaultExecutionOptions? options = null);
    VaultNodeDetails Grant(string vpath, string userPublicKeyPath, string rights = "read", string? name = null);
    Task<VaultNodeDetails> GrantAsync(string vpath, string userPublicKeyPath, string rights = "read", string? name = null, CancellationToken cancellationToken = default);

    /// <summary>Revokes a user's grant on <paramref name="vpath"/>. <paramref name="user"/> is a key id, a
    /// unique user name, or a public key file. Requires the admin right; the owner cannot be revoked.</summary>
    VaultNodeDetails Revoke(string vpath, string user);
    Task<VaultNodeDetails> RevokeAsync(string vpath, string user, CancellationToken cancellationToken = default);

    /// <summary>Verifies the vault's journal hash chain and freshness manifest. Returns the status
    /// messages on success; throws when an integrity check fails.</summary>
    IReadOnlyList<string> Verify();
    Task<IReadOnlyList<string>> VerifyAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<string>> VerifyAsync(CancellationToken cancellationToken, int? maxDegreeOfParallelism) =>
        VerifyAsync(cancellationToken);

    /// <summary>Like <see cref="VerifyAsync(CancellationToken)"/>, but returns the result as a structured
    /// report (counts, generation, warnings; the status lines are in <see cref="VaultVerificationReport.Messages"/>).
    /// Throws when an integrity check fails.</summary>
    Task<VaultVerificationReport> VerifyReportAsync(CancellationToken cancellationToken = default, int? maxDegreeOfParallelism = null);
}
