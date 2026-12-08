namespace TheVault.Wpf;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        UiLanguage.Use(UiStateStore.Instance.WpfLanguage);
        base.OnStartup(e);
    }
}
