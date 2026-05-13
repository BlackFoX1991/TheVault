namespace TheVault.WinForms;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        IVaultToolkit toolkit = new VaultToolkit();
        using StartupWizardForm wizardForm = new StartupWizardForm(toolkit);
        if (wizardForm.ShowDialog() != DialogResult.OK || wizardForm.SessionContext is null)
        {
            return;
        }

        Application.Run(new MainForm(wizardForm.SessionContext));
    }
}
