using System.Text.RegularExpressions;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// The GUI switches between a light and a dark palette at run time. These checks read the WPF sources as
/// text (this test project does not load WPF): both palettes define the same keys, every icon color has a
/// dark counterpart, colors are not hard-coded outside the palettes, and palette colors are referenced
/// dynamically so a theme switch reaches them.
/// </summary>
public sealed partial class ThemeResourceTests
{
    private static readonly string Wpf = Path.Combine(RepositoryRoot(), "TheVault.Wpf");

    [Fact]
    public void BothPalettes_DefineTheSameKeys()
    {
        var light = PaletteKeys("Palette.Light.xaml");
        var dark = PaletteKeys("Palette.Dark.xaml");

        Assert.NotEmpty(light);
        Assert.Equal(light.Order(), dark.Order());
    }

    [Fact]
    public void EveryIconColor_HasADarkColor()
    {
        string icons = File.ReadAllText(Path.Combine(Wpf, "ExplorerIcons.xaml"));
        string table = File.ReadAllText(Path.Combine(Wpf, "Themes", "IconPalette.cs"));
        var mapped = MappedColor().Matches(table).Select(match => match.Groups[1].Value.ToUpperInvariant()).ToHashSet();

        var missing = HexColor().Matches(icons).Select(match => match.Value.ToUpperInvariant()).Distinct()
            .Where(color => !mapped.Contains(color)).ToList();

        Assert.Empty(missing);
    }

    [Fact]
    public void Xaml_HasNoFixedColorsOutsideThePalettes()
    {
        var offenders = new List<string>();
        foreach (string file in Directory.EnumerateFiles(Wpf, "*.xaml", SearchOption.AllDirectories))
        {
            string name = Path.GetFileName(file);
            if (IsBuildOutput(file) || name.StartsWith("Palette.", StringComparison.Ordinal) || name == "ExplorerIcons.xaml")
                continue;
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                if (HexColor().IsMatch(lines[i]) || NamedLightColor().IsMatch(lines[i]))
                    offenders.Add($"{name}:{i + 1}: {lines[i].Trim()}");
            }
        }

        Assert.Empty(offenders);
    }

    [Fact]
    public void PaletteColors_AreReferencedDynamically()
    {
        var keys = PaletteKeys("Palette.Light.xaml");
        var offenders = new List<string>();
        foreach (string file in Directory.EnumerateFiles(Wpf, "*.xaml", SearchOption.AllDirectories).Where(file => !IsBuildOutput(file)))
        {
            foreach (Match match in StaticReference().Matches(File.ReadAllText(file)))
            {
                if (keys.Contains(match.Groups[1].Value))
                    offenders.Add($"{Path.GetFileName(file)}: {match.Value}");
            }
        }

        Assert.Empty(offenders);
    }

    private static HashSet<string> PaletteKeys(string file) =>
        PlainKey().Matches(File.ReadAllText(Path.Combine(Wpf, "Themes", file))).Select(match => match.Groups[1].Value).ToHashSet();

    private static bool IsBuildOutput(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal) ||
        path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal);

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "TheVault.slnx")))
                return directory.FullName;
        }
        throw new DirectoryNotFoundException("Repository root (TheVault.slnx) not found above " + AppContext.BaseDirectory);
    }

    [GeneratedRegex(@"x:Key=""([A-Za-z]+)""")]
    private static partial Regex PlainKey();

    [GeneratedRegex(@"#[0-9A-Fa-f]{6}(?:[0-9A-Fa-f]{2})?\b")]
    private static partial Regex HexColor();

    [GeneratedRegex(@"\[""(#[0-9A-Fa-f]{6})""\]")]
    private static partial Regex MappedColor();

    /// <summary>Light named colors that would stay light in the dark theme. White text on the title bar and
    /// on primary buttons is fine in both themes and is not matched.</summary>
    [GeneratedRegex(@"(?:Background|Fill|RowBackground|AlternatingRowBackground)=""(?:White|WhiteSmoke|LightGray|Gainsboro)""|Value=""(?:WhiteSmoke|LightGray|Gainsboro)""")]
    private static partial Regex NamedLightColor();

    [GeneratedRegex(@"\{StaticResource ([A-Za-z]+)\}")]
    private static partial Regex StaticReference();
}
