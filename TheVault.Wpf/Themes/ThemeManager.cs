using System.Runtime.InteropServices;
using System.Windows.Interop;
using Microsoft.Win32;

namespace TheVault.Wpf;

internal enum ThemeMode { System, Light, Dark }

/// <summary>
/// Switches the app between the light and the dark palette while it runs. The palette is the first merged
/// dictionary of the application resources; every color reference is a DynamicResource, so replacing that
/// dictionary repaints all open windows. For the dark theme a recolored copy of the icons is merged on top
/// of ExplorerIcons.xaml. <see cref="ThemeMode.System"/> follows the Windows app setting and its changes.
/// </summary>
internal static class ThemeManager
{
    private const string PersonalizeKey = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private static readonly Uri LightPalette = new("pack://application:,,,/TheVault.Wpf;component/Themes/Palette.Light.xaml");
    private static readonly Uri DarkPalette = new("pack://application:,,,/TheVault.Wpf;component/Themes/Palette.Dark.xaml");

    private static ResourceDictionary? _darkIcons;
    private static bool _initialized;

    public static ThemeMode Mode { get; private set; } = ThemeMode.System;
    public static bool IsDark { get; private set; }

    /// <summary>Raised on the UI thread after the palette changed.</summary>
    public static event Action? Changed;

    public static ThemeMode Parse(string? value) =>
        Enum.TryParse(value, ignoreCase: true, out ThemeMode mode) && Enum.IsDefined(mode) ? mode : ThemeMode.System;

    public static void Initialize(string? setting)
    {
        if (!_initialized)
        {
            _initialized = true;
            RibbonTheme.Register();
            SystemEvents.UserPreferenceChanged += SystemPreferenceChanged;
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, _) =>
            {
                if (sender is Window window)
                    ApplyWindowFrame(window);
            }));
            Application.Current.Exit += (_, _) => SystemEvents.UserPreferenceChanged -= SystemPreferenceChanged;
        }
        Mode = Parse(setting);
        Apply(force: true);
    }

    public static void SetMode(ThemeMode mode)
    {
        Mode = mode;
        Apply(force: false);
    }

    internal static bool SystemPrefersDark() =>
        Registry.GetValue(PersonalizeKey, "AppsUseLightTheme", 1) is int light && light == 0;

    private static void SystemPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (Mode == ThemeMode.System && e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color)
            Application.Current?.Dispatcher.BeginInvoke(() => Apply(force: false));
    }

    private static void Apply(bool force)
    {
        bool dark = Mode == ThemeMode.Dark || (Mode == ThemeMode.System && SystemPrefersDark());
        if (!force && dark == IsDark)
            return;
        IsDark = dark;

        var merged = Application.Current.Resources.MergedDictionaries;
        merged[0] = new ResourceDictionary { Source = dark ? DarkPalette : LightPalette };
        if (_darkIcons is not null)
        {
            merged.Remove(_darkIcons);
            _darkIcons = null;
        }
        if (dark && merged.FirstOrDefault(IsIconDictionary) is { } icons)
        {
            _darkIcons = IconPalette.CreateDarkIcons(icons);
            merged.Add(_darkIcons);
        }

        foreach (Window window in Application.Current.Windows)
            ApplyWindowFrame(window);
        Changed?.Invoke();
    }

    private static bool IsIconDictionary(ResourceDictionary dictionary) =>
        dictionary.Source?.OriginalString.EndsWith("ExplorerIcons.xaml", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>Asks Windows to draw the frame parts it owns (border, shadow edge) in the matching theme.</summary>
    private static void ApplyWindowFrame(Window window)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 18985))
            return;
        nint handle = new WindowInteropHelper(window).Handle;
        if (handle == 0)
            return;
        const int useImmersiveDarkMode = 20;
        int value = IsDark ? 1 : 0;
        _ = DwmSetWindowAttribute(handle, useImmersiveDarkMode, ref value, sizeof(int));
    }

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
