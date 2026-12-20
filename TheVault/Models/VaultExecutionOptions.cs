namespace TheVault.Models;

public sealed class VaultExecutionOptions
{
    public const int MaximumFileWorkers = 8;

    public IProgress<VaultOperationProgress>? Progress { get; init; }

    /// <summary>Maximum concurrent file or chunk workers. A null value selects up to four workers automatically.</summary>
    public int? MaxDegreeOfParallelism { get; init; }

    public CancellationToken CancellationToken { get; init; } = CancellationToken.None;

    /// <summary>
    /// In a vault that enforces signed contents: hand out content that no valid signature covers (it may
    /// have been slipped in by a member without the write right). Set it only for content the caller has
    /// decided to trust.
    /// </summary>
    public bool AllowUnverifiedContent { get; init; }

    internal static int ResolveFileWorkers(int? configured, int workItems) =>
        Math.Clamp(configured ?? Math.Clamp(Environment.ProcessorCount, 1, 4), 1,
            Math.Clamp(workItems, 1, MaximumFileWorkers));
}
