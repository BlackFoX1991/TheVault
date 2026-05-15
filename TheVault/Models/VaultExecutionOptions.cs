namespace TheVault.Models;

public sealed class VaultExecutionOptions
{
    public IProgress<VaultOperationProgress>? Progress { get; init; }

    public int? MaxDegreeOfParallelism { get; init; }

    public CancellationToken CancellationToken { get; init; } = CancellationToken.None;
}
