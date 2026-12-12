namespace TheVault.Api.Workspace;

/// <summary>What one sync round did. Paths are relative to the workspace (<c>/</c>-separated).</summary>
public sealed class WorkspaceSyncReport
{
    public int Uploaded { get; internal set; }
    public int Downloaded { get; internal set; }
    public int Moved { get; internal set; }
    public int DeletedInVault { get; internal set; }
    public int DeletedLocally { get; internal set; }
    public int FoldersCreated { get; internal set; }

    /// <summary>Both sides changed a file: the vault version stays at the path, the local version was saved
    /// next to it under the given name (in the workspace and in the vault).</summary>
    public List<(string Path, string ConflictCopy)> Conflicts { get; } = new();

    /// <summary>Changes the vault refused for lack of rights (the local state was kept or restored).</summary>
    public List<(string Path, string Message)> Denied { get; } = new();

    /// <summary>Changes that failed and are retried in the next round (busy file, invalid name …).</summary>
    public List<(string Path, string Message)> Failed { get; } = new();

    /// <summary>Local deletions held back by the mass-delete guard; see
    /// <see cref="VaultWorkspace.SyncAsync"/> with approval, or <see cref="VaultWorkspace.RestorePendingDeletionsAsync"/>.</summary>
    public List<string> PendingDeletions { get; } = new();

    public List<string> Warnings { get; } = new();

    public bool DeletionApprovalNeeded => PendingDeletions.Count > 0;

    public bool HasChanges => Uploaded + Downloaded + Moved + DeletedInVault + DeletedLocally + FoldersCreated + Conflicts.Count > 0;
}
