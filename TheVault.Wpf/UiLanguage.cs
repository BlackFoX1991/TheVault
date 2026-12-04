using System.ComponentModel;
using System.Globalization;
using System.Resources;
using System.Windows.Data;
using System.Windows.Markup;

namespace TheVault.Wpf;

public sealed class UiLanguage : INotifyPropertyChanged
{
    private static readonly ResourceManager Resources = new("TheVault.Wpf.Resources.Strings", typeof(UiLanguage).Assembly);
    internal static IReadOnlyList<LanguageOption> Options { get; } =
    [
        new("en-US", "English (United States)"),
        new("de-DE", "Deutsch (Deutschland)"),
        new("ru-RU", "Русский (Россия)")
    ];

    internal static UiLanguage Instance { get; } = new();
    private CultureInfo _culture = CultureInfo.GetCultureInfo(Options[0].Tag);

    private UiLanguage() { }

    public event PropertyChangedEventHandler? PropertyChanged;
    internal static CultureInfo Culture => Instance._culture;
    public XmlLanguage Language => XmlLanguage.GetLanguage(_culture.Name);
    public string this[string key] => Resources.GetString(key, _culture) ?? key;

    internal static string T(string key) => Instance[key];
    internal static string T(string key, params object?[] values) => string.Format(Culture, T(key), values);

    internal static void Use(string? tag)
    {
        string selected = Options.FirstOrDefault(option => string.Equals(option.Tag, tag, StringComparison.OrdinalIgnoreCase))?.Tag
            ?? Options[0].Tag;
        if (Culture.Name == selected)
            return;

        Instance._culture = CultureInfo.GetCultureInfo(selected);
        Instance.PropertyChanged?.Invoke(Instance, new PropertyChangedEventArgs("Item[]"));
        Instance.PropertyChanged?.Invoke(Instance, new PropertyChangedEventArgs(nameof(Language)));
    }

    internal sealed record LanguageOption(string Tag, string Label);
}

[MarkupExtensionReturnType(typeof(string))]
public sealed class TrExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{key}]") { Source = UiLanguage.Instance, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
}
