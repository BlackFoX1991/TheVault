namespace TheVault.Services;

internal sealed class VaultBatchProgressReporter
{
    private readonly VaultExecutionOptions? _options;
    private readonly long _totalUnits;
    private readonly string _unitName;
    private readonly object _syncRoot = new();
    private readonly Dictionary<string, long> _itemProgress = new(StringComparer.Ordinal);
    private long _completedUnits;

    public VaultBatchProgressReporter(VaultExecutionOptions? options, long totalUnits, string unitName)
    {
        _options = options;
        _totalUnits = Math.Max(totalUnits, 1L);
        _unitName = string.IsNullOrWhiteSpace(unitName) ? "items" : unitName;
    }

    public void Report(string status, string? currentItem, bool isIndeterminate = false)
    {
        lock (_syncRoot)
            VaultService.ReportProgress(_options, status, currentItem, _completedUnits, _totalUnits, _unitName, isIndeterminate);
    }

    public void Complete(string status, string? currentItem) =>
        _options?.Progress?.Report(new VaultOperationProgress(status, currentItem, _totalUnits, _totalUnits, _unitName));

    public Action<long, long> CreateFileProgressCallback(string itemKey, string? fallbackItem, string status, long totalItemUnits)
    {
        long normalizedItemUnits = Math.Max(totalItemUnits, 1L);
        return (completedUnits, reportedTotalUnits) =>
        {
            long scaledUnits = ScaleUnits(completedUnits, reportedTotalUnits, normalizedItemUnits);
            ReportItemProgress(itemKey, fallbackItem, status, scaledUnits);
        };
    }

    public void MarkItemCompleted(string itemKey, string? fallbackItem, string status, long totalItemUnits)
    {
        ReportItemProgress(itemKey, fallbackItem, status, Math.Max(totalItemUnits, 1L));
    }

    private void ReportItemProgress(string itemKey, string? fallbackItem, string status, long completedUnits)
    {
        lock (_syncRoot)
        {
            _itemProgress.TryGetValue(itemKey, out long previousUnits);
            long normalizedUnits = Math.Clamp(completedUnits, 0L, _totalUnits);
            _itemProgress[itemKey] = normalizedUnits;
            _completedUnits = Math.Clamp(_completedUnits + normalizedUnits - previousUnits, 0L, _totalUnits);
            VaultService.ReportProgress(_options, status, fallbackItem, _completedUnits, _totalUnits, _unitName);
        }
    }

    private static long ScaleUnits(long completedUnits, long reportedTotalUnits, long targetUnits)
    {
        if (targetUnits <= 0L)
        {
            return 0L;
        }

        if (reportedTotalUnits <= 0L)
        {
            return 0L;
        }

        double scaledUnits = targetUnits * completedUnits / (double)reportedTotalUnits;
        return Math.Clamp((long)Math.Round(scaledUnits, MidpointRounding.AwayFromZero), 0L, targetUnits);
    }
}
