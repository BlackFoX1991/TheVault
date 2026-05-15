namespace TheVault.WinForms;

internal partial class VaultPathSelectionDialog : Form
{
    private readonly bool _allowFolderCreation;
    private readonly string _currentVaultPath;

    public VaultPathSelectionDialog(IReadOnlyList<RecentVaultEntry> recentVaults, string? currentVaultPath, bool allowFolderCreation)
    {
        _allowFolderCreation = allowFolderCreation;
        _currentVaultPath = currentVaultPath ?? string.Empty;

        InitializeComponent();
        PopulateRecentVaults(recentVaults, currentVaultPath);
        UpdateActionState();
    }

    public string SelectedVaultPath { get; private set; } = string.Empty;

    public string? SelectedKeyPath { get; private set; }

    public bool UseRecentVaultKeyPath { get; private set; }

    private void PopulateRecentVaults(IReadOnlyList<RecentVaultEntry> recentVaults, string? currentVaultPath)
    {
        string currentPath = NormalizePath(currentVaultPath);

        recentVaultsListView.BeginUpdate();
        recentVaultsListView.Items.Clear();

        foreach (RecentVaultEntry recentVault in recentVaults)
        {
            if (string.IsNullOrWhiteSpace(recentVault.VaultPath))
            {
                continue;
            }

            ListViewItem item = new ListViewItem(recentVault.VaultPath)
            {
                Tag = recentVault
            };

            item.SubItems.Add(string.IsNullOrWhiteSpace(recentVault.KeyPath) ? "(default vault key)" : recentVault.KeyPath);
            item.SubItems.Add(recentVault.LastOpenedUtc.ToLocalTime().ToString("g"));
            recentVaultsListView.Items.Add(item);

            if (item.Selected)
            {
                continue;
            }

            if (string.Equals(NormalizePath(recentVault.VaultPath), currentPath, StringComparison.OrdinalIgnoreCase))
            {
                item.Selected = true;
            }
        }

        recentVaultsListView.EndUpdate();

        if (recentVaultsListView.Items.Count > 0 && recentVaultsListView.SelectedItems.Count == 0)
        {
            recentVaultsListView.Items[0].Selected = true;
        }

        hintLabel.Text = recentVaultsListView.Items.Count == 0
            ? "No recent vaults have been saved yet. Use Browse Folder to select a vault location."
            : "Double-click a recent vault to reuse its path directly.";
    }

    private void RecentVaultsListView_SelectedIndexChanged(object? sender, EventArgs e)
    {
        UpdateActionState();
    }

    private void RecentVaultsListView_ItemActivate(object? sender, EventArgs e)
    {
        UseSelectedRecentVault();
    }

    private void UseSelectedButton_Click(object? sender, EventArgs e)
    {
        UseSelectedRecentVault();
    }

    private void BrowseFolderButton_Click(object? sender, EventArgs e)
    {
        using FolderBrowserDialog dialog = new FolderBrowserDialog
        {
            Description = "Select the vault folder.",
            ShowNewFolderButton = _allowFolderCreation,
            UseDescriptionForTitle = true
        };

        if (Directory.Exists(_currentVaultPath))
        {
            dialog.SelectedPath = _currentVaultPath;
        }

        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        SelectedVaultPath = dialog.SelectedPath;
        SelectedKeyPath = null;
        UseRecentVaultKeyPath = false;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void UseSelectedRecentVault()
    {
        if (recentVaultsListView.SelectedItems.Count == 0 || recentVaultsListView.SelectedItems[0].Tag is not RecentVaultEntry recentVault)
        {
            return;
        }

        SelectedVaultPath = recentVault.VaultPath;
        SelectedKeyPath = recentVault.KeyPath;
        UseRecentVaultKeyPath = true;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void UpdateActionState()
    {
        useSelectedButton.Enabled = recentVaultsListView.SelectedItems.Count > 0;
    }

    private static string NormalizePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        string expandedPath = Environment.ExpandEnvironmentVariables(path.Trim());
        try
        {
            return Path.GetFullPath(expandedPath);
        }
        catch
        {
            return expandedPath;
        }
    }
}
