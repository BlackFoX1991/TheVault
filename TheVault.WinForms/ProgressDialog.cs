namespace TheVault.WinForms;

public partial class ProgressDialog : Form
{
    private readonly Func<object?> _operation;
    private Exception? _error;
    private object? _result;

    private ProgressDialog(string title, string message, Func<object?> operation)
    {
        InitializeComponent();
        Text = title;
        messageLabel.Text = message;
        _operation = operation ?? throw new ArgumentNullException(nameof(operation));
    }

    public static void Execute(IWin32Window? owner, string title, string message, Action operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        Execute<object?>(owner, title, message, () =>
        {
            operation();
            return null;
        });
    }

    public static T Execute<T>(IWin32Window? owner, string title, string message, Func<T> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);

        using ProgressDialog dialog = new ProgressDialog(title, message, () => operation());
        dialog.ShowDialog(owner);
        if (dialog._error is not null)
        {
            ExceptionDispatchInfo.Capture(dialog._error).Throw();
        }

        return dialog._result is T result ? result : default!;
    }

    private async void ProgressDialog_Shown(object? sender, EventArgs e)
    {
        try
        {
            _result = await Task.Run(_operation);
            DialogResult = DialogResult.OK;
        }
        catch (Exception ex)
        {
            _error = ex;
            DialogResult = DialogResult.Abort;
        }

        Close();
    }
}
