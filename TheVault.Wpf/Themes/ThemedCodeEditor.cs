using System.Runtime.CompilerServices;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Rendering;

namespace TheVault.Wpf;

/// <summary>
/// AvalonEdit's built-in syntax definitions are made for a light background, and they are frozen, so they
/// cannot be recolored in place. This editor installs a colorizer that, in the dark theme, lightens each
/// foreground color until it reads on the editor background, and redraws when the theme changes.
/// </summary>
internal sealed class ThemedCodeEditor : ICSharpCode.AvalonEdit.TextEditor
{
    public ThemedCodeEditor()
    {
        Loaded += (_, _) => ThemeManager.Changed += Redraw;
        Unloaded += (_, _) => ThemeManager.Changed -= Redraw;
    }

    private void Redraw() => TextArea.TextView.Redraw();

    protected override IVisualLineTransformer CreateColorizer(IHighlightingDefinition highlightingDefinition) =>
        new ThemedHighlightingColorizer(highlightingDefinition);

    private sealed class ThemedHighlightingColorizer(IHighlightingDefinition definition) : HighlightingColorizer(definition)
    {
        private static readonly ConditionalWeakTable<HighlightingColor, HighlightingColor> DarkColors = new();

        protected override void ApplyColorToElement(VisualLineElement element, HighlightingColor color)
        {
            base.ApplyColorToElement(element, ThemeManager.IsDark ? DarkColors.GetValue(color, ForDarkBackground) : color);
        }

        private static HighlightingColor ForDarkBackground(HighlightingColor color)
        {
            HighlightingColor copy = color.Clone();
            if (copy.Foreground?.GetColor(null) is Color foreground)
                copy.Foreground = new SimpleHighlightingBrush(EditorColors.Readable(foreground));
            if (copy.Background?.GetColor(null) is Color background)
                copy.Background = new SimpleHighlightingBrush(EditorColors.Wash(background));
            copy.Freeze();
            return copy;
        }
    }
}

/// <summary>Color arithmetic for the dark editor: contrast against the dark panel color.</summary>
internal static class EditorColors
{
    private static readonly Color DarkPanel = Color.FromRgb(0x1A, 0x1F, 0x27);

    /// <summary>Raises the lightness (keeping hue and saturation) until the contrast reaches 4.5:1.</summary>
    internal static Color Readable(Color color)
    {
        ToHsl(color, out double hue, out double saturation, out double lightness);
        Color result = color;
        while (Contrast(result, DarkPanel) < 4.5 && lightness < 0.92)
        {
            lightness = Math.Min(0.92, lightness + 0.03);
            result = FromHsl(hue, saturation, lightness, color.A);
        }
        return result;
    }

    /// <summary>A light background tint becomes a dark wash of the same hue.</summary>
    internal static Color Wash(Color color)
    {
        ToHsl(color, out double hue, out double saturation, out _);
        return FromHsl(hue, Math.Min(saturation, 0.45), 0.2, color.A);
    }

    private static double Contrast(Color a, Color b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(Color color)
    {
        static double Channel(byte value)
        {
            double c = value / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
    }

    private static void ToHsl(Color color, out double hue, out double saturation, out double lightness)
    {
        double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        lightness = (max + min) / 2;
        if (max == min)
        {
            hue = saturation = 0;
            return;
        }
        double delta = max - min;
        saturation = lightness > 0.5 ? delta / (2 - max - min) : delta / (max + min);
        hue = max == r ? (g - b) / delta + (g < b ? 6 : 0) : max == g ? (b - r) / delta + 2 : (r - g) / delta + 4;
        hue /= 6;
    }

    private static Color FromHsl(double hue, double saturation, double lightness, byte alpha)
    {
        if (saturation == 0)
        {
            byte gray = (byte)Math.Round(lightness * 255);
            return Color.FromArgb(alpha, gray, gray, gray);
        }
        double q = lightness < 0.5 ? lightness * (1 + saturation) : lightness + saturation - lightness * saturation;
        double p = 2 * lightness - q;
        static double Channel(double p, double q, double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            return t < 1.0 / 6 ? p + (q - p) * 6 * t : t < 0.5 ? q : t < 2.0 / 3 ? p + (q - p) * (2.0 / 3 - t) * 6 : p;
        }
        return Color.FromArgb(alpha,
            (byte)Math.Round(Channel(p, q, hue + 1.0 / 3) * 255),
            (byte)Math.Round(Channel(p, q, hue) * 255),
            (byte)Math.Round(Channel(p, q, hue - 1.0 / 3) * 255));
    }
}
