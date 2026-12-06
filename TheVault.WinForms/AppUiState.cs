namespace TheVault.WinForms;

internal sealed class AppUiState
{
    public WindowLayoutSettings MainWindow { get; set; } = new();
    public WindowLayoutSettings? WpfWindow { get; set; }
    public string? WpfLanguage { get; set; }
    public int? FileWorkerCount { get; set; }

    /// <summary>Whether the multi-step startup wizard is shown on launch. When false, the GUI opens
    /// the compact open dialog (prefilled with the most recent vault) instead.</summary>
    public bool ShowStartupWizard { get; set; } = true;

    /// <summary>Whether the main window size/position and splitter positions are remembered.</summary>
    public bool RememberWindowLayout { get; set; } = true;

    /// <summary>Default for the "compress file contents" option when creating a new vault.</summary>
    public bool DefaultCompressContent { get; set; }

    /// <summary>Default for the "find private key on external drives" option for new vaults.</summary>
    public bool DefaultPreferExternalKey { get; set; }

    /// <summary>Auto-lock the session after this many minutes of inactivity. 0 disables auto-lock.</summary>
    public int AutoLockMinutes { get; set; }

    /// <summary>Whether the vault integrity is verified automatically right after opening.</summary>
    public bool VerifyOnOpen { get; set; }

    /// <summary>Per-file-extension icons shown in the explorer list. The key is the lowercase extension
    /// including the leading dot (e.g. <c>.pdf</c>); the value is a Base64-encoded PNG.</summary>
    public Dictionary<string, string> FileTypeIcons { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Base64-encoded PNG shown for directories. <c>null</c> uses the built-in default.</summary>
    public string? FolderIcon { get; set; }

    /// <summary>Base64-encoded PNG shown for files without a per-extension icon. <c>null</c> uses the
    /// built-in default.</summary>
    public string? GenericFileIcon { get; set; }

    /// <summary>The explorer list view mode, stored as the name of a <see cref="View"/> value
    /// (e.g. <c>Details</c>, <c>LargeIcon</c>). Defaults to <see cref="View.Details"/>.</summary>
    public string EntryListViewMode { get; set; } = nameof(View.Details);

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

    /// <summary>Optional friendly name for the vault. Used as a label and as the subfolder under
    /// <c>VAULT_KEYS</c> when locating the private key on external drives.</summary>
    public string? Name { get; set; }

    /// <summary>When set, the private key is searched on external drives under
    /// <c>&lt;drive&gt;\VAULT_KEYS\&lt;Name&gt;</c> before falling back to the configured/default key path.</summary>
    public bool PreferExternalKey { get; set; }

    public DateTime LastOpenedUtc { get; set; }
}
