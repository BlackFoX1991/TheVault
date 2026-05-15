namespace TheVault.Models;

public sealed record VaultOperationProgress(
    string Status,
    string? CurrentItem,
    long CompletedUnits,
    long TotalUnits,
    string UnitName = "items",
    bool IsIndeterminate = false)
{
    public double? Percentage =>
        !IsIndeterminate && TotalUnits > 0
            ? Math.Clamp(CompletedUnits * 100d / TotalUnits, 0d, 100d)
            : null;
}
