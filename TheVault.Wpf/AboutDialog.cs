using System.Diagnostics;
using System.Windows.Automation;
using System.Windows.Media.Imaging;

namespace TheVault.Wpf;

internal static partial class VaultDialogs
{
    internal static void About(Window owner)
    {
        const string profileUrl = "https://github.com/BlackFoX1991";
        var dialog = new ExplorerDialog(T("AboutTheVault"), "Info", T("Close"), VaultVersion.Display, width: 520, cancel: null);
        var logo = new Image
        {
            Source = new BitmapImage(new Uri("pack://application:,,,/TheVault.Wpf;component/Assets/TheVault-Logo.png")),
            Height = 136,
            Margin = new Thickness(12, 4, 12, 4),
            Stretch = Stretch.Uniform
        };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        AutomationProperties.SetName(logo, "TheVault");
        var brand = new Border { Child = logo, CornerRadius = new CornerRadius(8) };
        brand.SetResourceReference(Border.BackgroundProperty, "TitleBrush");
        dialog.Body.Children.Add(brand);
        dialog.Body.Children.Add(new TextBlock
        {
            Text = "Your Data. Your Keys. Your Control.",
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 15, 0, 6)
        });
        var copyright = ExplorerDialog.Note("© 2026 Artur Löwen-Laubach");
        copyright.TextAlignment = TextAlignment.Center;
        dialog.Body.Children.Add(copyright);

        var profile = dialog.Action(dialog.Body, "github.com/BlackFoX1991", () =>
        {
            using var browser = Process.Start(new ProcessStartInfo(profileUrl) { UseShellExecute = true });
            return Task.CompletedTask;
        });
        profile.HorizontalAlignment = HorizontalAlignment.Center;
        profile.Margin = new Thickness(0, 3, 0, 0);
        profile.ToolTip = profileUrl;

        ExplorerDialog.Show(owner, dialog, allowLocked: true);
    }
}
