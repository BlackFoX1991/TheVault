namespace TheVault.Wpf;

internal sealed class AppUiState
{
    public WindowLayoutSettings? WpfWindow { get; set; }
    public string? WpfLanguage { get; set; }

    /// <summary>Color theme: "System" (follow Windows), "Light" or "Dark".</summary>
    public string? Theme { get; set; }
    public int? FileWorkerCount { get; set; }

    /// <summary>Whether the main window size and position are remembered.</summary>
    public bool RememberWindowLayout { get; set; } = true;

    /// <summary>Default for the "compress file contents" option when creating a new vault.</summary>
    public bool DefaultCompressContent { get; set; }

    /// <summary>Default for the "find private key on external drives" option for new vaults.</summary>
    public bool DefaultPreferExternalKey { get; set; }

    /// <summary>The program last chosen with "Other program…" for opening workspaces.</summary>
    public string? WorkspaceProgram { get; set; }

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

    public string EntryListViewMode { get; set; } = nameof(LayoutMode.Details);

    public List<RecentVaultEntry> RecentVaults { get; set; } = new();

    /// <summary>Backup settings per vault on this computer, keyed by the full vault path. Kept apart from
    /// <see cref="RecentVaults"/> so clearing the recent list does not forget where backups go.</summary>
    public Dictionary<string, VaultBackupSettings> Backups { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

internal sealed class VaultBackupSettings
{
    /// <summary>Folder that receives the backups (they go to <c>TheVault-Backup\&lt;vault id&gt;</c> inside it).</summary>
    public string? Target { get; set; }

    /// <summary>Back up when TheVault closes or another vault is opened.</summary>
    public bool OnClose { get; set; } = true;

    public DateTime? LastBackupUtc { get; set; }
}

internal enum LayoutMode { Details, List, Tiles }

internal sealed class WindowLayoutSettings
{
    public WindowState WindowState { get; set; } = WindowState.Normal;

    public int Left { get; set; }

    public int Top { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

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
