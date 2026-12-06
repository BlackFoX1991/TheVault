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

    public bool ShowStartupWizard
    {
        get
        {
            lock (_sync)
            {
                return _state.ShowStartupWizard;
            }
        }
        set
        {
            lock (_sync)
            {
                _state.ShowStartupWizard = value;
                PersistState();
            }
        }
    }

    public bool RememberWindowLayout
    {
        get { lock (_sync) { return _state.RememberWindowLayout; } }
        set { lock (_sync) { _state.RememberWindowLayout = value; PersistState(); } }
    }

    public string? WpfLanguage
    {
        get { lock (_sync) { return _state.WpfLanguage; } }
    }

    public void SaveWpfLanguage(string language)
    {
        lock (_sync)
        {
            if (string.Equals(_state.WpfLanguage, language, StringComparison.Ordinal))
                return;

            string? previous = _state.WpfLanguage;
            _state.WpfLanguage = language;
            try { WriteState(); }
            catch
            {
                _state.WpfLanguage = previous;
                throw;
            }
        }
    }

    public bool DefaultCompressContent
    {
        get { lock (_sync) { return _state.DefaultCompressContent; } }
        set { lock (_sync) { _state.DefaultCompressContent = value; PersistState(); } }
    }

    public int? FileWorkerCount
    {
        get
        {
            lock (_sync)
                return _state.FileWorkerCount is int workers ? Math.Clamp(workers, 1, VaultExecutionOptions.MaximumFileWorkers) : null;
        }
        set
        {
            lock (_sync)
            {
                if (_state.FileWorkerCount == value)
                    return;
                _state.FileWorkerCount = value;
                PersistState();
            }
        }
    }

    public bool DefaultPreferExternalKey
    {
        get { lock (_sync) { return _state.DefaultPreferExternalKey; } }
        set { lock (_sync) { _state.DefaultPreferExternalKey = value; PersistState(); } }
    }

    public int AutoLockMinutes
    {
        get { lock (_sync) { return _state.AutoLockMinutes; } }
        set { lock (_sync) { _state.AutoLockMinutes = value < 0 ? 0 : value; PersistState(); } }
    }

    public bool VerifyOnOpen
    {
        get { lock (_sync) { return _state.VerifyOnOpen; } }
        set { lock (_sync) { _state.VerifyOnOpen = value; PersistState(); } }
    }

    public View EntryListViewMode
    {
        get
        {
            lock (_sync)
            {
                return Enum.TryParse(_state.EntryListViewMode, out View mode) ? mode : View.Details;
            }
        }
        set
        {
            lock (_sync)
            {
                string name = value.ToString();
                if (string.Equals(_state.EntryListViewMode, name, StringComparison.Ordinal))
                {
                    return;
                }

                _state.EntryListViewMode = name;
                PersistState();
            }
        }
    }

    public string? FolderIcon
    {
        get { lock (_sync) { return _state.FolderIcon; } }
    }

    public string? GenericFileIcon
    {
        get { lock (_sync) { return _state.GenericFileIcon; } }
    }

    public IReadOnlyDictionary<string, string> GetFileTypeIcons()
    {
        lock (_sync)
        {
            return new Dictionary<string, string>(_state.FileTypeIcons, StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>Replaces the icon configuration in a single atomic write. A <c>null</c> value clears
    /// the corresponding default icon; entries with empty values are ignored.</summary>
    public void SaveIconSettings(string? folderIcon, string? genericFileIcon, IReadOnlyDictionary<string, string> fileTypeIcons)
    {
        ArgumentNullException.ThrowIfNull(fileTypeIcons);

        lock (_sync)
        {
            _state.FolderIcon = string.IsNullOrWhiteSpace(folderIcon) ? null : folderIcon;
            _state.GenericFileIcon = string.IsNullOrWhiteSpace(genericFileIcon) ? null : genericFileIcon;

            _state.FileTypeIcons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> pair in fileTypeIcons)
            {
                string extension = NormalizeExtension(pair.Key);
                if (extension.Length > 1 && !string.IsNullOrWhiteSpace(pair.Value))
                {
                    _state.FileTypeIcons[extension] = pair.Value;
                }
            }

            PersistState();
        }
    }

    /// <summary>Normalizes a file extension to lowercase with a single leading dot (e.g. <c>PDF</c> or
    /// <c>.PDF</c> become <c>.pdf</c>). Returns <c>"."</c> for blank input.</summary>
    public static string NormalizeExtension(string? extension)
    {
        string trimmed = (extension ?? string.Empty).Trim().TrimStart('.').ToLowerInvariant();
        return "." + trimmed;
    }

    public void RemoveRecentVault(string vaultPath)
    {
        if (string.IsNullOrWhiteSpace(vaultPath))
        {
            return;
        }

        string normalizedVaultPath = NormalizePath(vaultPath);
        lock (_sync)
        {
            if (_state.RecentVaults.RemoveAll(entry => string.Equals(entry.VaultPath, normalizedVaultPath, StringComparison.OrdinalIgnoreCase)) > 0)
            {
                PersistState();
            }
        }
    }

    public void ClearRecentVaults()
    {
        lock (_sync)
        {
            if (_state.RecentVaults.Count == 0)
            {
                return;
            }

            _state.RecentVaults.Clear();
            PersistState();
        }
    }

    public RecentVaultEntry? FindVault(string vaultPath)
    {
        if (string.IsNullOrWhiteSpace(vaultPath))
        {
            return null;
        }

        string normalizedVaultPath = NormalizePath(vaultPath);
        lock (_sync)
        {
            RecentVaultEntry? match = _state.RecentVaults
                .FirstOrDefault(entry => string.Equals(entry.VaultPath, normalizedVaultPath, StringComparison.OrdinalIgnoreCase));
            return match is null ? null : Clone(match);
        }
    }

    public WindowLayoutSettings? GetMainWindowLayout()
    {
        lock (_sync)
        {
            return Clone(_state.MainWindow);
        }
    }

    internal WindowLayoutSettings? GetWpfWindowLayout()
    {
        lock (_sync)
        {
            return _state.WpfWindow is { } layout ? Clone(layout) : null;
        }
    }

    internal void SaveWpfWindowLayout(WindowLayoutSettings layout)
    {
        lock (_sync)
        {
            _state.WpfWindow = Clone(layout);
            PersistState();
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

    public void RememberRecentVault(string vaultPath, string? keyPath, string? name = null, bool preferExternalKey = false)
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
                Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim(),
                PreferExternalKey = preferExternalKey,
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
        try { WriteState(); }
        catch
        {
            // UI state persistence must never block the application flow.
        }
    }

    private void WriteState()
    {
        string? directoryPath = Path.GetDirectoryName(_settingsFilePath);
        if (!string.IsNullOrWhiteSpace(directoryPath))
            Directory.CreateDirectory(directoryPath);

        string json = JsonSerializer.Serialize(_state, new JsonSerializerOptions { WriteIndented = true });
        string temporaryPath = $"{_settingsFilePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temporaryPath, json);
            File.Move(temporaryPath, _settingsFilePath, overwrite: true);
        }
        finally
        {
            try { File.Delete(temporaryPath); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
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
            Name = source.Name,
            PreferExternalKey = source.PreferExternalKey,
            LastOpenedUtc = source.LastOpenedUtc
        };
    }
}
