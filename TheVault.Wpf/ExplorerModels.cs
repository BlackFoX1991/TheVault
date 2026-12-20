using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace TheVault.Wpf;

public abstract class NotifyModel : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Notify([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;

        field = value;
        Notify(name);
        return true;
    }
}

public sealed class ExplorerEntry : NotifyModel
{
    private long? _size;
    private bool _sizePending;

    internal ExplorerEntry(VaultEntryView source, ImageSource icon, bool showPath)
    {
        Source = source;
        Icon = icon;
        DisplayName = showPath ? source.Path : source.Name;
        _size = IsDirectory ? null : source.Size;
        _sizePending = IsDirectory && source.CanList && !showPath;
    }

    public VaultEntryView Source { get; }
    public string Path => Source.Path;
    public string DisplayName { get; }
    public ImageSource Icon { get; private set; }

    private bool _isWorkspace;
    /// <summary>This folder is open as a workspace.</summary>
    public bool IsWorkspace
    {
        get => _isWorkspace;
        internal set => Set(ref _isWorkspace, value);
    }
    public bool IsDirectory => Source.Type == "dir";

    /// <summary>No valid signature covers this file's content (vaults with signed contents): it is only
    /// handed out after the user agrees.</summary>
    public bool IsUnverified => Source.ContentStatus is VaultContentStatus.Invalid or VaultContentStatus.Unsigned;

    public string UnverifiedTooltip => Source.ContentStatus == VaultContentStatus.Unsigned ? T("ContentUnsignedTooltip") : T("ContentInvalidTooltip");
    public string Type => IsDirectory ? T("Folder") : T("File");
    public string Modified => FormatTimestamp(Source.ModifiedUtc);
    public string Access
    {
        get
        {
            var access = new List<string>();
            if (IsDirectory ? Source.CanList : Source.CanRead) access.Add(IsDirectory ? T("ListContents") : T("Read"));
            if (Source.CanWrite) access.Add(T("Write"));
            if (Source.CanGrant) access.Add(T("Grant"));
            if (Source.CanDelete) access.Add(T("Delete"));
            return access.Count == 0 ? "—" : string.Join(", ", access);
        }
    }
    public long? Size
    {
        get => _size;
        internal set { if (Set(ref _size, value)) Notify(nameof(SizeLabel)); }
    }
    public string SizeLabel => Size is long bytes ? FormatBytes(bytes) : _sizePending ? "…" : "—";

    internal void RefreshPresentation(ImageSource icon)
    {
        Icon = icon;
        Notify(nameof(Icon));
        Notify(nameof(Modified));
        Notify(nameof(Access));
        Notify(nameof(Type));
        Notify(nameof(SizeLabel));
    }

    internal void FinishSizeLookup()
    {
        if (_sizePending)
        {
            _sizePending = false;
            Notify(nameof(SizeLabel));
        }
    }

    internal static string FormatTimestamp(string utc) =>
        DateTimeOffset.TryParse(utc, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset date)
            ? date.ToLocalTime().ToString("g", Culture)
            : utc;

    internal static string FormatBytes(long bytes)
    {
        string[] units = ["Bytes", "Kilobytes", "Megabytes", "Gigabytes", "Terabytes"];
        int unit = 0;
        double size = bytes;
        while (size >= 1024 && unit < units.Length - 1)
        {
            unit++;
            size /= 1024;
        }

        return size.ToString("0.##", Culture) + " " + T(units[unit]);
    }
}

public sealed class ExplorerFolder : NotifyModel
{
    private bool _isExpanded;
    private bool _isSelected;
    private readonly string _name;

    internal ExplorerFolder(string path, string name, bool canExpand = true, bool canCreate = false)
    {
        Path = path;
        _name = name;
        CanCreate = canCreate;
        if (canExpand)
            Children.Add(new ExplorerFolder(string.Empty, string.Empty, false));
    }

    public string Path { get; }
    public string Name => IsPlaceholder ? T("Loading") : Path == "/" ? T("Vault") : _name;
    public bool IsPlaceholder => Path.Length == 0;
    public ObservableCollection<ExplorerFolder> Children { get; } = new();
    public bool IsExpanded { get => _isExpanded; set => Set(ref _isExpanded, value); }
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
    internal bool IsLoaded { get; set; }
    internal bool CanCreate { get; set; }

    internal void RefreshLanguage()
    {
        if (IsPlaceholder || Path == "/")
            Notify(nameof(Name));
        foreach (ExplorerFolder child in Children)
            child.RefreshLanguage();
    }
}

public sealed record ExplorerBreadcrumb(string Name, string Path, bool HasSeparator);
public sealed record ExplorerInfo(string Label, string Value);

internal sealed class ExplorerCommand(Func<object?, Task> execute, Func<object?, bool> canExecute) : ICommand
{
    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => canExecute(parameter);
    public async void Execute(object? parameter)
    {
        if (CanExecute(parameter))
            await execute(parameter);
    }
}
