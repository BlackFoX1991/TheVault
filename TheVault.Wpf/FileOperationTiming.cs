using System.Diagnostics;

namespace TheVault.Wpf;

internal enum FileOperationKind { None, Encrypt, Decrypt }
internal enum FileOperationResult { Completed, Canceled, Failed }

internal sealed class FileOperationTiming(FileOperationKind kind, string activity)
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private TransferSample? _firstSample;
    private long _completedBytes;
    private TimeSpan? _remaining;

    internal FileOperationKind Kind { get; } = kind;
    internal FileOperationResult? Result { get; private set; }
    internal double? Percentage { get; private set; }
    internal string Title => Result is null ? activity : Kind == FileOperationKind.Encrypt ? T("Encryption") : T("Decryption");

    internal string TimeText
    {
        get
        {
            string duration = FormatDuration(_clock.Elapsed);
            return Result switch
            {
                FileOperationResult.Completed => T("CompletedIn", duration),
                FileOperationResult.Canceled => T("CanceledAfter", duration),
                FileOperationResult.Failed => T("FailedAfter", duration),
                _ when _remaining is { } time => T("ElapsedRemaining", duration, FormatDuration(time)),
                _ => T("Elapsed", duration)
            };
        }
    }

    internal void Observe(VaultOperationProgress progress)
    {
        if (Result is not null || progress.UnitName != "bytes" || progress.Percentage is not { } percentage)
            return;

        TimeSpan now = _clock.Elapsed;
        if (_firstSample is null || _firstSample.TotalBytes != progress.TotalUnits)
        {
            _firstSample = new TransferSample(now, progress.CompletedUnits, progress.TotalUnits);
            _completedBytes = 0;
            _remaining = null;
        }
        // Reports from parallel files can reach the dispatcher out of order.
        if (progress.CompletedUnits < _completedBytes)
            return;

        _completedBytes = progress.CompletedUnits;
        Percentage = percentage;
        long remainingBytes = progress.TotalUnits - _completedBytes;
        long transferredBytes = _completedBytes - _firstSample.CompletedBytes;
        double sampleSeconds = (now - _firstSample.Time).TotalSeconds;
        _remaining = null;
        if (remainingBytes > 0 && transferredBytes > 0 && sampleSeconds >= 1)
        {
            double estimate = sampleSeconds * remainingBytes / transferredBytes;
            if (estimate < TimeSpan.MaxValue.TotalSeconds)
                _remaining = TimeSpan.FromSeconds(estimate);
        }
    }

    internal void Finish(FileOperationResult result)
    {
        _clock.Stop();
        Result = result;
    }

    private static string FormatDuration(TimeSpan time)
    {
        if (time.TotalSeconds < 1) return T("LessThanOneSecond");
        if (time.TotalHours >= 1) return $"{(long)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}";
        return $"{time.Minutes:00}:{time.Seconds:00}";
    }

    private sealed record TransferSample(TimeSpan Time, long CompletedBytes, long TotalBytes);
}
