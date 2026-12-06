namespace TheVault.WinForms;

public partial class ProgressDialog : Form
{
    private readonly Func<VaultExecutionOptions, Task<object?>> _operation;
    private readonly Stopwatch _stopwatch = new();
    private readonly System.Windows.Forms.Timer _uiTimer;
    private Exception? _error;
    private object? _result;
    private VaultOperationProgress? _lastProgress;

    private ProgressDialog(string title, string message, Func<VaultExecutionOptions, Task<object?>> operation)
    {
        InitializeComponent();
        Text = title;
        messageLabel.Text = message;
        _operation = operation ?? throw new ArgumentNullException(nameof(operation));
        _uiTimer = new System.Windows.Forms.Timer
        {
            Interval = 250
        };
        _uiTimer.Tick += UiTimer_Tick;

        statusValueLabel.Text = "Waiting to start...";
        currentItemValueLabel.Text = "Waiting to start...";
        progressSummaryLabel.Text = "Calculating progress...";
        elapsedValueLabel.Text = FormatDuration(TimeSpan.Zero);
        remainingValueLabel.Text = "Calculating...";
    }

    public static void Execute(IWin32Window? owner, string title, string message, Action operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        Execute<object?>(
            owner,
            title,
            message,
            options => Task.Run(() =>
            {
                operation();
                return (object?)null;
            }, options.CancellationToken));
    }

    public static void Execute(IWin32Window? owner, string title, string message, Action<VaultExecutionOptions> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        Execute<object?>(
            owner,
            title,
            message,
            options => Task.Run(() =>
            {
                operation(options);
                return (object?)null;
            }, options.CancellationToken));
    }

    public static T Execute<T>(IWin32Window? owner, string title, string message, Func<T> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return Execute(
            owner,
            title,
            message,
            options => Task.Run(operation, options.CancellationToken));
    }

    public static T Execute<T>(IWin32Window? owner, string title, string message, Func<VaultExecutionOptions, T> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return Execute(
            owner,
            title,
            message,
            options => Task.Run(() => operation(options), options.CancellationToken));
    }

    public static void Execute(IWin32Window? owner, string title, string message, Func<VaultExecutionOptions, Task> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        Execute<object?>(
            owner,
            title,
            message,
            async options =>
            {
                await operation(options);
                return null;
            });
    }

    public static T Execute<T>(IWin32Window? owner, string title, string message, Func<VaultExecutionOptions, Task<T>> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);

        using ProgressDialog dialog = new ProgressDialog(title, message, async options => await operation(options));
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
            VaultExecutionOptions options = new VaultExecutionOptions
            {
                MaxDegreeOfParallelism = UiStateStore.Instance.FileWorkerCount,
                Progress = new Progress<VaultOperationProgress>(HandleProgressUpdate)
            };

            _stopwatch.Start();
            _uiTimer.Start();
            _result = await _operation(options);
            DialogResult = DialogResult.OK;
        }
        catch (Exception ex)
        {
            _error = ex;
            DialogResult = DialogResult.Abort;
        }
        finally
        {
            _uiTimer.Stop();
            _uiTimer.Dispose();
            _stopwatch.Stop();
            Close();
        }
    }

    private void HandleProgressUpdate(VaultOperationProgress progress)
    {
        _lastProgress = progress;
        UpdateProgressUi(progress);
    }

    private void UiTimer_Tick(object? sender, EventArgs e)
    {
        elapsedValueLabel.Text = FormatDuration(_stopwatch.Elapsed);
        remainingValueLabel.Text = FormatRemainingTime(_lastProgress, _stopwatch.Elapsed);
    }

    private void UpdateProgressUi(VaultOperationProgress progress)
    {
        statusValueLabel.Text = string.IsNullOrWhiteSpace(progress.Status) ? "Working..." : progress.Status;
        currentItemValueLabel.Text = string.IsNullOrWhiteSpace(progress.CurrentItem) ? "(none)" : progress.CurrentItem;
        progressSummaryLabel.Text = BuildProgressSummary(progress);

        if (progress.Percentage is double percentage)
        {
            if (progressBar.Style != ProgressBarStyle.Continuous)
            {
                progressBar.Style = ProgressBarStyle.Continuous;
                progressBar.Minimum = 0;
                progressBar.Maximum = 1000;
            }

            int value = (int)Math.Round(percentage * 10d, MidpointRounding.AwayFromZero);
            progressBar.Value = Math.Clamp(value, progressBar.Minimum, progressBar.Maximum);
        }
        else
        {
            if (progressBar.Style != ProgressBarStyle.Marquee)
            {
                progressBar.Style = ProgressBarStyle.Marquee;
                progressBar.MarqueeAnimationSpeed = 30;
            }
        }

        elapsedValueLabel.Text = FormatDuration(_stopwatch.Elapsed);
        remainingValueLabel.Text = FormatRemainingTime(progress, _stopwatch.Elapsed);
    }

    private static string BuildProgressSummary(VaultOperationProgress progress)
    {
        if (progress.Percentage is not double percentage)
        {
            return "Calculating progress...";
        }

        if (string.Equals(progress.UnitName, "bytes", StringComparison.OrdinalIgnoreCase))
        {
            return string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"{percentage:0.0}% ({FormatByteSize(progress.CompletedUnits)} / {FormatByteSize(progress.TotalUnits)})");
        }

        return string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{percentage:0.0}% ({progress.CompletedUnits:N0} / {progress.TotalUnits:N0} {progress.UnitName})");
    }

    private static string FormatRemainingTime(VaultOperationProgress? progress, TimeSpan elapsed)
    {
        if (progress?.Percentage is not double percentage)
        {
            return "Calculating...";
        }

        if (percentage >= 100d || progress.CompletedUnits >= progress.TotalUnits)
        {
            return FormatDuration(TimeSpan.Zero);
        }

        if (progress.CompletedUnits <= 0 || progress.TotalUnits <= 0)
        {
            return "Calculating...";
        }

        double remainingUnits = progress.TotalUnits - progress.CompletedUnits;
        double ticksPerUnit = elapsed.Ticks / (double)progress.CompletedUnits;
        TimeSpan remaining = TimeSpan.FromTicks((long)Math.Max(0d, ticksPerUnit * remainingUnits));
        return FormatDuration(remaining);
    }

    private static string FormatDuration(TimeSpan duration)
    {
        return duration.ToString(@"hh\:mm\:ss", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string FormatByteSize(long bytes)
    {
        string[] suffixes = ["B", "KB", "MB", "GB", "TB"];
        double value = Math.Max(bytes, 0L);
        int suffixIndex = 0;
        while (value >= 1024d && suffixIndex < suffixes.Length - 1)
        {
            value /= 1024d;
            suffixIndex++;
        }

        return string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"{value:0.0} {suffixes[suffixIndex]}");
    }
}
