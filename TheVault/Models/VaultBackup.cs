namespace TheVault.Models;

/// <summary>One backup of a vault: a complete copy of its encrypted files at one point in time.</summary>
/// <param name="Id">Name of the backup (UTC time stamp, <c>yyyyMMdd-HHmmss</c>).</param>
/// <param name="Machine">Computer that made the backup.</param>
/// <param name="FileCount">Files in the backup (the journal included).</param>
/// <param name="TotalBytes">Size of the vault at that time.</param>
/// <param name="AddedBytes">Bytes this backup stored that no earlier backup held.</param>
/// <param name="Generation">The vault generation, when the caller knew it (an open session does; a backup
/// without password cannot read it).</param>
public sealed record VaultBackupSet(string Id, string VaultId, DateTimeOffset CreatedUtc, string Machine, int FileCount, long TotalBytes, long AddedBytes,
    long? Generation = null);

/// <summary>Result of a backup run.</summary>
/// <param name="Folder">The folder holding every backup of this vault (<c>&lt;target&gt;\TheVault-Backup\&lt;vault id&gt;</c>).</param>
/// <param name="FilesAdded">Files whose content no earlier backup held.</param>
/// <param name="RemovedSets">Older backups removed by the retention rule.</param>
public sealed record VaultBackupResult(VaultBackupSet Set, string Folder, int FilesAdded, long BytesAdded, IReadOnlyList<string> RemovedSets);

/// <summary>Result of checking a backup.</summary>
/// <param name="Problems">Missing or damaged files; empty when the backup is intact.</param>
/// <param name="Deep">With the password: the check of the vault restored from the backup (null when it was
/// not requested or failed; a failure is listed in <paramref name="Problems"/>).</param>
public sealed record VaultBackupVerification(VaultBackupSet Set, int FilesChecked, IReadOnlyList<string> Problems, VaultVerificationReport? Deep = null)
{
    public bool IsValid => Problems.Count == 0;
}

/// <summary>
/// The state an open session knows: its generation, and the metadata MAC of <c>vault.json</c> it was read
/// from. A backup records the generation only while <c>vault.json</c> still carries that MAC, so a change made
/// elsewhere in the meantime never gets a stale number.
/// </summary>
public sealed record VaultStateStamp(long Generation, string MetadataMac);

/// <summary>Result of restoring a backup into a new folder.</summary>
public sealed record VaultBackupRestoreResult(VaultBackupSet Set, string VaultPath, VaultVerificationReport Report);
