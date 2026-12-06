namespace TheVault.Models;

public sealed class VaultExecutionOptions
{
    public const int MaximumFileWorkers = 8;

    public IProgress<VaultOperationProgress>? Progress { get; init; }

    /// <summary>Maximum concurrent file or chunk workers. A null value selects up to four workers automatically.</summary>
    public int? MaxDegreeOfParallelism { get; init; }

    public CancellationToken CancellationToken { get; init; } = CancellationToken.None;

    internal static int ResolveFileWorkers(int? configured, int workItems) =>
        Math.Clamp(configured ?? Math.Clamp(Environment.ProcessorCount, 1, 4), 1,
            Math.Clamp(workItems, 1, MaximumFileWorkers));
}
