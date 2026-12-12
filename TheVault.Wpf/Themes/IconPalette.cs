using System.Globalization;

namespace TheVault.Wpf;

/// <summary>
/// Dark-theme colors for the icons in ExplorerIcons.xaml. The icons are drawn once, in light-theme colors;
/// for the dark theme each one is cloned and every brush is recolored through this table: dark strokes
/// become light tints of the same hue, light fills become dark washes. A new icon color needs an entry
/// here (a test checks that every color in ExplorerIcons.xaml has one).
/// </summary>
internal static class IconPalette
{
    internal static IReadOnlyDictionary<string, string> Dark { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        // Greens (success, add)
        ["#17755F"] = "#95E5D2",
        ["#187356"] = "#96E4CB",
        ["#287354"] = "#A0DAC2",
        ["#E7F5EE"] = "#2F4B3D",
        // Blues (strokes)
        ["#215DA9"] = "#95B8E5",
        ["#225EA0"] = "#96BBE3",
        ["#2262A9"] = "#95BBE4",
        ["#2463AA"] = "#96BAE4",
        ["#285FA7"] = "#98B8E1",
        ["#295CA3"] = "#99B7E0",
        ["#2A5DAB"] = "#99B5E1",
        ["#2C5D97"] = "#9CBADD",
        ["#2D649B"] = "#9CBDDE",
        ["#2E5EA5"] = "#9BB6DE",
        ["#315F97"] = "#9EBADB",
        ["#345B89"] = "#A2BAD8",
        ["#385D8C"] = "#A3BAD6",
        ["#3D6389"] = "#A6BDD4",
        ["#435974"] = "#ADBBCD",
        // Blue fills
        ["#CFE5FF"] = "#223B59",
        ["#D8E9FC"] = "#223C59",
        ["#E4EFFA"] = "#263D54",
        // Amber (warning, timer) and red (delete)
        ["#824B0A"] = "#EEC18B",
        ["#946016"] = "#E9C490",
        ["#FFF1D8"] = "#4A3A1E",
        ["#A92D42"] = "#DF9AA6",
        // Folder: a warm body with a deeper outline, so the shape reads on a dark background
        ["#FFD483"] = "#EBB24E",
        ["#FFD891"] = "#EDB656",
        ["#B26D14"] = "#D49A3E",
        ["#AF6810"] = "#D3973A",
    };

    /// <summary>Clones every <see cref="DrawingImage"/> of <paramref name="source"/> with dark-theme colors.</summary>
    internal static ResourceDictionary CreateDarkIcons(ResourceDictionary source)
    {
        var dark = new ResourceDictionary();
        foreach (object key in source.Keys)
        {
            if (source[key] is not DrawingImage image)
                continue;
            DrawingImage copy = image.Clone();
            Recolor(copy.Drawing);
            copy.Freeze();
            dark[key] = copy;
        }
        return dark;
    }

    private static void Recolor(Drawing? drawing)
    {
        switch (drawing)
        {
            case DrawingGroup group:
                foreach (Drawing child in group.Children)
                    Recolor(child);
                break;
            case GeometryDrawing geometry:
                geometry.Brush = Map(geometry.Brush);
                if (geometry.Pen is { } pen)
                    pen.Brush = Map(pen.Brush);
                break;
        }
    }

    private static Brush? Map(Brush? brush)
    {
        if (brush is not SolidColorBrush solid)
            return brush;
        Color color = solid.Color;
        string key = string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", color.R, color.G, color.B);
        if (!Dark.TryGetValue(key, out string? mapped))
            return brush;
        Color target = (Color)ColorConverter.ConvertFromString(mapped);
        target.A = color.A;
        return new SolidColorBrush(target) { Opacity = solid.Opacity };
    }
}
