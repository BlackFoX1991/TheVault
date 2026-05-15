namespace TheVault.WinForms;

internal sealed class AppUiState
{
    public WindowLayoutSettings MainWindow { get; set; } = new();

    public List<RecentVaultEntry> RecentVaults { get; set; } = new();
}

internal sealed class WindowLayoutSettings
{
    public FormWindowState WindowState { get; set; } = FormWindowState.Normal;

    public int Left { get; set; }

    public int Top { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

    public int? BrowserSplitterDistance { get; set; }

    public int? SidebarSplitterDistance { get; set; }
}

internal sealed class RecentVaultEntry
{
    public string VaultPath { get; set; } = string.Empty;

    public string? KeyPath { get; set; }

    public DateTime LastOpenedUtc { get; set; }
}
