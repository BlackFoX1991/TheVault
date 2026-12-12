namespace TheVault.Models;

public enum VaultChangeKind { CreateDirectory, WriteFile, Delete, Move }

/// <summary>
/// One change of a batch applied with a single commit. <see cref="ExpectedRevision"/> guards against
/// overwriting what someone else changed meanwhile: a file is written, deleted or moved only while its
/// revision still matches (<c>null</c> for a new file means "must not exist yet").
/// </summary>
public sealed record VaultChange(VaultChangeKind Kind, string Path, string? SourcePath = null, string? ExpectedRevision = null,
    string? Destination = null)
{
    public static VaultChange CreateDirectory(string path) => new(VaultChangeKind.CreateDirectory, path);

    /// <param name="expectedRevision"><c>null</c> creates a new file and fails if the path exists.</param>
    public static VaultChange WriteFile(string path, string sourcePath, string? expectedRevision) =>
        new(VaultChangeKind.WriteFile, path, sourcePath, expectedRevision);

    /// <summary>Deletes a file (revision checked) or an empty directory. A path that is already gone counts
    /// as applied.</summary>
    public static VaultChange Delete(string path, string? expectedRevision) =>
        new(VaultChangeKind.Delete, path, ExpectedRevision: expectedRevision);

    public static VaultChange Move(string from, string to, string? expectedRevision) =>
        new(VaultChangeKind.Move, from, ExpectedRevision: expectedRevision, Destination: to);
}

public enum VaultChangeStatus
{
    Applied,
    /// <summary>The vault changed meanwhile (revision mismatch, path taken, folder not empty or gone).</summary>
    Conflict,
    /// <summary>The caller lacks the right for this change.</summary>
    Denied,
    /// <summary>The change itself is invalid (bad name, source file missing).</summary>
    Failed
}

/// <param name="Revision">The entry's revision after the change (for a delete, <c>null</c>).</param>
public sealed record VaultChangeResult(VaultChange Change, VaultChangeStatus Status, string? Revision, string? Message)
{
    public bool Applied => Status == VaultChangeStatus.Applied;
}
