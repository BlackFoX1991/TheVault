using System.Windows.Controls.Ribbon;
using System.Windows.Shapes;

namespace TheVault.Wpf;

/// <summary>
/// The WPF ribbon templates paint fixed white sheens over the ribbon background (title bar, group area,
/// tab content, group hover). On the light palette they are invisible; on the dark one they turn the ribbon
/// grey. Each instance of those templates gets the sheens cleared as it loads, so the ribbon shows only the
/// palette colors it is given. The tab headers have their own template in ExplorerTheme.xaml.
/// </summary>
internal static class RibbonTheme
{
    private static readonly string[] SheenParts =
        ["groupsBorder", "titleBarBackground", "QatTopHostLeftBorder", "QatTopHostRightBorder", "OverlayRect", "InnerOverlayRect", "PART_HotBackground"];

    private static bool _registered;

    public static void Register()
    {
        if (_registered)
            return;
        _registered = true;
        foreach (Type type in new[] { typeof(Ribbon), typeof(RibbonTab), typeof(RibbonGroup) })
            EventManager.RegisterClassHandler(type, FrameworkElement.LoadedEvent, new RoutedEventHandler(ClearSheens));
    }

    private static void ClearSheens(object sender, RoutedEventArgs e)
    {
        if (sender is not Control { Template: { } template } control)
            return;
        foreach (string name in SheenParts)
        {
            switch (template.FindName(name, control))
            {
                case Border border:
                    border.Background = Brushes.Transparent;
                    if (name.StartsWith("QatTopHost", StringComparison.Ordinal))
                        border.BorderBrush = Brushes.Transparent;
                    break;
                case Shape shape:
                    shape.Fill = Brushes.Transparent;
                    break;
            }
        }
    }
}
