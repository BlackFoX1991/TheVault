namespace TheVault.Wpf;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        UiLanguage.Use(UiStateStore.Instance.WpfLanguage);
        ThemeManager.Initialize(UiStateStore.Instance.Theme);
        base.OnStartup(e);
    }
}
