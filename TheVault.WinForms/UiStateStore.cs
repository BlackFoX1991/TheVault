using System.Text.Json;

namespace TheVault.WinForms;

internal sealed class UiStateStore
{
    private const int MaxRecentVaults = 12;
    private static readonly Lazy<UiStateStore> _instance = new(() => new UiStateStore());
    private readonly object _sync = new();
    private readonly string _settingsFilePath;
    private AppUiState _state;

    private UiStateStore()
    {
        string settingsRoot = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(settingsRoot))
        {
            settingsRoot = AppContext.BaseDirectory;
        }

        _settingsFilePath = Path.Combine(settingsRoot, "TheVault", "winforms-ui-state.json");
        _state = LoadState();
    }

    public static UiStateStore Instance => _instance.Value;

    public WindowLayoutSettings? GetMainWindowLayout()
    {
        lock (_sync)
        {
            return Clone(_state.MainWindow);
        }
    }

    public IReadOnlyList<RecentVaultEntry> GetRecentVaults()
    {
        lock (_sync)
        {
            return _state.RecentVaults
                .Where(entry => !string.IsNullOrWhiteSpace(entry.VaultPath))
                .OrderByDescending(entry => entry.LastOpenedUtc)
                .Take(MaxRecentVaults)
                .Select(Clone)
                .ToArray();
        }
    }

    public void SaveMainWindowLayout(WindowLayoutSettings layout)
    {
        ArgumentNullException.ThrowIfNull(layout);

        lock (_sync)
        {
            _state.MainWindow = Clone(layout);
            PersistState();
        }
    }

    public void RememberRecentVault(string vaultPath, string? keyPath)
    {
        if (string.IsNullOrWhiteSpace(vaultPath))
        {
            return;
        }

        string normalizedVaultPath = NormalizePath(vaultPath);
        string? normalizedKeyPath = string.IsNullOrWhiteSpace(keyPath) ? null : NormalizePath(keyPath);

        lock (_sync)
        {
            _state.RecentVaults.RemoveAll(entry => string.Equals(entry.VaultPath, normalizedVaultPath, StringComparison.OrdinalIgnoreCase));
            _state.RecentVaults.Insert(0, new RecentVaultEntry
            {
                VaultPath = normalizedVaultPath,
                KeyPath = normalizedKeyPath,
                LastOpenedUtc = DateTime.UtcNow
            });

            while (_state.RecentVaults.Count > MaxRecentVaults)
            {
                _state.RecentVaults.RemoveAt(_state.RecentVaults.Count - 1);
            }

            PersistState();
        }
    }

    private AppUiState LoadState()
    {
        try
        {
            if (!File.Exists(_settingsFilePath))
            {
                return new AppUiState();
            }

            string json = File.ReadAllText(_settingsFilePath);
            return JsonSerializer.Deserialize<AppUiState>(json) ?? new AppUiState();
        }
        catch
        {
            return new AppUiState();
        }
    }

    private void PersistState()
    {
        try
        {
            string? directoryPath = Path.GetDirectoryName(_settingsFilePath);
            if (!string.IsNullOrWhiteSpace(directoryPath))
            {
                Directory.CreateDirectory(directoryPath);
            }

            string json = JsonSerializer.Serialize(_state, new JsonSerializerOptions
            {
                WriteIndented = true
            });

            File.WriteAllText(_settingsFilePath, json);
        }
        catch
        {
            // UI state persistence must never block the application flow.
        }
    }

    private static string NormalizePath(string path)
    {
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

    private static WindowLayoutSettings Clone(WindowLayoutSettings source)
    {
        return new WindowLayoutSettings
        {
            WindowState = source.WindowState,
            Left = source.Left,
            Top = source.Top,
            Width = source.Width,
            Height = source.Height,
            BrowserSplitterDistance = source.BrowserSplitterDistance,
            SidebarSplitterDistance = source.SidebarSplitterDistance
        };
    }

    private static RecentVaultEntry Clone(RecentVaultEntry source)
    {
        return new RecentVaultEntry
        {
            VaultPath = source.VaultPath,
            KeyPath = source.KeyPath,
            LastOpenedUtc = source.LastOpenedUtc
        };
    }
}
