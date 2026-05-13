namespace TheVault.Api;

public interface IVaultClient
{
    VaultConnectionOptions Connection { get; }

    VaultOverview GetOverview();
    VaultSessionInfo GetSessionInfo();
    string GetPreferredStartDirectory();
    bool CanEnterDirectory(string vpath);
    VaultDirectoryView BrowseDirectory(string vpath = "/");
    VaultTreeNode GetTree(string vpath = "/");
    VaultNodeDetails GetNodeDetails(string vpath);
    VaultFileContent ReadFileContent(string vpath);
    byte[] ReadFileBytes(string vpath);
    IReadOnlyList<VaultUserView> GetUsers();
    VaultNodeDetails CreateDirectory(string vpath);
    ImportResult Import(string sourcePath, string vpath);
    VaultNodeDetails WriteText(string vpath, string text);
    VaultNodeDetails WriteBytes(string vpath, byte[] content);
    VaultNodeDetails WriteFromFile(string vpath, string sourcePath);
    FileExportResult ExportFile(string vpath, string outputPath);
    VaultNodeDetails Copy(string from, string to);
    VaultNodeDetails Move(string from, string to);
    void Delete(string vpath);
    VaultNodeDetails Grant(string vpath, string userPublicKeyPath, string rights = "read", string? name = null);
}
