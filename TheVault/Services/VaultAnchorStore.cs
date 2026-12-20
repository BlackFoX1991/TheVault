namespace TheVault.Services;

/// <summary>
/// Portable anti-rollback anchor. The vault's freshness manifest detects rollback of an individual
/// file, but a complete-snapshot rollback (someone restores the whole vault folder from an older,
/// internally-consistent copy) is undetectable from inside the vault. This stores a tiny, MAC-protected
/// record (vault id + generation + journal head hash) <b>next to the private key</b>, which travels with
/// the user and is separate from the vault snapshot. On open the recorded generation is compared to the
/// vault's; a regression is a confirmed rollback.
///
/// <para>Trust-on-first-use and best-effort by design: a missing anchor (fresh medium) is simply
/// established, never blocked, and writing the anchor never fails an operation (e.g. read-only USB).
/// Only a <em>confirmed</em> generation regression throws. This keeps the vault fully portable.</para>
///
/// <para>Anchor v2 additionally pins the vault owner's key id. The owner key decides who receives a
/// slot for every new file, and anyone with the vault password can rewrite the metadata; a changed
/// owner id is therefore reported like a rollback, and re-trusting it is an explicit decision
/// ('reset-anchor').</para>
///
/// <para>Anchor v3 is keyed by the vault's anchor secret instead of the vault key, so a password rotation
/// no longer invalidates the anchors of the other members, and it is kept per line of states: a vault
/// restored from a backup starts a new line (<see cref="VaultMetadata.Lineage"/>), so the restored copy and
/// the original can both stay in use without reporting each other as rollbacks. An anchor only ever moves
/// forward; only 'reset-anchor' may record an older state.</para>
///
/// <para>The anchor protects against someone who can replace the vault folder but not the key folder. It
/// does not protect against a member who knows the vault password: that member can rewrite the metadata,
/// including its generation.</para>
/// </summary>
internal static class VaultAnchorStore
{
    private const int CurrentVersion = 3;
    private const int OwnerPinVersion = 2;
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LockRetryDelay = TimeSpan.FromMilliseconds(25);

    public sealed class AnchorEntry
    {
        /// <summary>0/1 = legacy entry (no owner pin), 2 = owner id pinned, MAC keyed by the vault key,
        /// 3 = MAC keyed by the vault's anchor secret (survives password rotations).</summary>
        public int Version { get; set; }

        public string? OwnerId { get; set; }

        public long Generation { get; set; }

        public string? JournalHeadHash { get; set; }

        public string MacBase64 { get; set; } = string.Empty;

        public string UpdatedUtc { get; set; } = string.Empty;

        /// <summary>The vault enforces signed rights and contents (v3 entries; part of the MAC when set). A
        /// state without them after this is a downgrade.</summary>
        public bool PermissionsSigned { get; set; }
    }

    private enum MapState
    {
        Missing,
        Loaded,
        Unreadable
    }

    private static string GetAnchorPath(string keyPath)
    {
        string directory = Path.GetDirectoryName(keyPath) ?? ".";
        string name = Path.GetFileNameWithoutExtension(keyPath);
        return Path.Combine(directory, name + ".anchors.json");
    }

    /// <summary>The map key of a vault's line of states: the vault id, plus the lineage of a restored copy.</summary>
    private static string EntryKey(VaultMetadata metadata) => EntryKey(metadata.VaultId, metadata.Lineage);

    private static string EntryKey(string vaultId, string? lineage)
    {
        return string.IsNullOrEmpty(lineage) ? vaultId : vaultId + "/" + lineage;
    }

    /// <summary>The MAC of an entry of <paramref name="version"/> stored under <paramref name="entryKey"/>, or
    /// <c>null</c> when this metadata cannot compute it (a v3 entry and a vault state without an anchor
    /// secret).</summary>
    private static string? ComputeMac(int version, byte[] vaultKey, VaultMetadata metadata, string entryKey, long generation, string? journalHeadHash, string? ownerId,
        bool permissionsSigned)
    {
        byte[] macKey;
        string text;
        if (version >= CurrentVersion)
        {
            if (!TryGetAnchorSecret(metadata, out byte[]? secret))
            {
                return null;
            }

            try
            {
                macKey = CryptoService.DeriveSubKey(secret, "TheVault.AnchorMac:v3:" + metadata.VaultId);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(secret);
            }

            text = $"v3|{entryKey}|{generation}|{journalHeadHash ?? string.Empty}|{(ownerId ?? string.Empty).ToLowerInvariant()}"
                + (permissionsSigned ? "|signed" : string.Empty);
        }
        else
        {
            macKey = CryptoService.DeriveSubKey(vaultKey, "TheVault.AnchorMac:v1:" + metadata.VaultId);
            text = version >= OwnerPinVersion
                ? $"v2|{metadata.VaultId}|{generation}|{journalHeadHash ?? string.Empty}|{(ownerId ?? string.Empty).ToLowerInvariant()}"
                : $"{metadata.VaultId}|{generation}|{journalHeadHash ?? string.Empty}";
        }

        try
        {
            return CryptoService.ComputeMac(macKey, Encoding.UTF8.GetBytes(text));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(macKey);
        }
    }

    private static bool TryGetAnchorSecret(VaultMetadata metadata, [NotNullWhen(true)] out byte[]? secret)
    {
        secret = null;
        if (string.IsNullOrEmpty(metadata.AnchorSecret))
        {
            return false;
        }

        try
        {
            secret = Convert.FromBase64String(metadata.AnchorSecret);
            return secret.Length >= 16;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Whether <paramref name="entry"/>, stored under <paramref name="entryKey"/> (default: this
    /// state's own key), carries a valid MAC for this vault.</summary>
    private static bool IsAuthentic(AnchorEntry entry, byte[] vaultKey, VaultMetadata metadata, string? entryKey = null)
    {
        string? expected = ComputeMac(entry.Version, vaultKey, metadata, entryKey ?? EntryKey(metadata), entry.Generation, entry.JournalHeadHash, entry.OwnerId,
            entry.Version >= CurrentVersion && entry.PermissionsSigned);
        return expected is not null && CryptoService.FixedTimeEqualsBase64(expected, entry.MacBase64);
    }

    private static (Dictionary<string, AnchorEntry> Map, MapState State) LoadMap(string anchorPath)
    {
        try
        {
            if (!File.Exists(anchorPath))
            {
                return (new Dictionary<string, AnchorEntry>(StringComparer.Ordinal), MapState.Missing);
            }

            Dictionary<string, AnchorEntry>? map = JsonSerializer.Deserialize<Dictionary<string, AnchorEntry>>(File.ReadAllText(anchorPath, Encoding.UTF8), JsonOptions.Pretty);
            return map is null
                ? (new Dictionary<string, AnchorEntry>(StringComparer.Ordinal), MapState.Unreadable)
                : (new Dictionary<string, AnchorEntry>(map, StringComparer.Ordinal), MapState.Loaded);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return (new Dictionary<string, AnchorEntry>(StringComparer.Ordinal), MapState.Unreadable);
        }
    }

    /// <summary>
    /// Throws when a valid anchor proves the vault has been rolled back to an older state. A missing or
    /// unverifiable anchor does not throw (trust-on-first-use). The caller must already have verified the
    /// metadata MAC with <paramref name="vaultKey"/> (so the key is known correct).
    /// </summary>
    public static void VerifyNoRollback(string keyPath, byte[] vaultKey, VaultMetadata metadata)
    {
        if (string.IsNullOrWhiteSpace(keyPath))
        {
            return;
        }

        string anchorPath = GetAnchorPath(keyPath);
        (Dictionary<string, AnchorEntry> map, MapState state) = LoadMap(anchorPath);
        if (state == MapState.Unreadable)
        {
            VaultOutput.Warn($"The anti-rollback anchor file next to your key cannot be read ({anchorPath}). A rollback of the vault to an older copy is not detected until it is replaced.");
            return;
        }

        if (!map.TryGetValue(EntryKey(metadata), out AnchorEntry? entry))
        {
            // First sight of this line of states. A restored copy whose original this key saw in a newer
            // state is an older state, which its member is told about once (then 'reset-anchor').
            if (metadata.LastRestore is { SourceGeneration: long source } restore && !string.IsNullOrEmpty(metadata.Lineage))
            {
                string parentKey = EntryKey(metadata.VaultId, restore.SourceLineage);
                if (map.TryGetValue(parentKey, out AnchorEntry? parent) && parent.Generation > source
                    && IsAuthentic(parent, vaultKey, metadata, parentKey))
                {
                    throw new InvalidDataException(
                        $"Rollback detected: this is an older state of the vault (generation {source}) than the one you last saw (generation {parent.Generation}). " +
                        RestoreNote(metadata) +
                        "If you accept the restored state, re-trust it with 'reset-anchor': " + anchorPath);
                }
            }

            return; // first sight
        }

        if (!IsAuthentic(entry, vaultKey, metadata))
        {
            if (entry.Version >= CurrentVersion && !TryGetAnchorSecret(metadata, out _) && metadata.Generation < entry.Generation)
            {
                // The anchor was written for a state that has the anchor secret; this state is older than
                // the secret and older than the anchor.
                throw new InvalidDataException(
                    $"Rollback detected: the vault is at generation {metadata.Generation} but the anchor next to the key recorded {entry.Generation}. " +
                    RestoreNote(metadata) +
                    "The vault folder may have been restored from an older copy. If this is intentional, re-trust it with 'reset-anchor': " + anchorPath);
            }

            // Tampered or stale anchor; do not block (TOFU), but make it visible.
            // The open that follows re-records the anchor from the current state (trust on first use).
            VaultOutput.Warn($"The anti-rollback anchor for this vault could not be verified ({anchorPath}). It is replaced with the current vault state, so a rollback to an older copy before this point is not detected. If you did not change the key folder, check that the vault was not restored from an older copy.");
            return;
        }

        if (entry.Version >= OwnerPinVersion
            && !string.Equals(entry.OwnerId ?? string.Empty, metadata.OwnerId ?? string.Empty, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"Owner key changed: the anchor next to your key pins the vault owner '{entry.OwnerId}', but the vault now names '{metadata.OwnerId}'. " +
                "Someone with the vault password may have replaced the owner key. If this change is intended, re-trust the vault with 'reset-anchor': " + anchorPath);
        }

        if (entry.Version >= CurrentVersion && entry.PermissionsSigned && !metadata.PermissionsSigned)
        {
            throw new InvalidDataException(
                "Signatures turned off: the anchor next to your key recorded that this vault enforces signed rights and contents, but the vault no longer does. " +
                "Someone with the vault password may have switched the checks off to slip in forged rights or content. " +
                "If this is intended (an older copy of the vault), re-trust it with 'reset-anchor': " + anchorPath);
        }

        if (metadata.Generation < entry.Generation)
        {
            throw new InvalidDataException(
                $"Rollback detected: the vault is at generation {metadata.Generation} but the anchor next to the key recorded {entry.Generation}. " +
                RestoreNote(metadata) +
                "The vault folder may have been restored from an older copy. If this is intentional, re-trust it with 'reset-anchor' or delete the anchor file: " + anchorPath);
        }

        if (metadata.Generation == entry.Generation
            && !string.Equals(metadata.JournalHeadHash ?? string.Empty, entry.JournalHeadHash ?? string.Empty, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                "Rollback/fork detected: the vault is at the anchored generation but its journal head differs from the anchor next to the key. " +
                RestoreNote(metadata) +
                "If this is intentional, re-trust it with 'reset-anchor' or delete the anchor file: " + anchorPath);
        }
    }

    /// <summary>"This vault was restored from the backup of … on … by …" when the metadata records a restore.
    /// Informational: anyone with the vault password could write it; the signed journal entry is the proof.</summary>
    private static string RestoreNote(VaultMetadata metadata)
    {
        if (metadata.LastRestore is not { } restore)
            return string.Empty;
        static string Date(string value) => DateTimeOffset.TryParse(value, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out DateTimeOffset time) ? time.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : value;
        return $"This vault was restored from the backup of {Date(restore.BackupUtc)} on {Date(restore.RestoredUtc)} by " +
            $"{restore.RestoredByName ?? restore.RestoredBy} (signed journal entry 'restore-backup'). ";
    }

    /// <summary>Records the vault's current generation in the anchor next to the key. Best-effort: any
    /// failure (e.g. a read-only key medium) is swallowed so it never breaks an operation.</summary>
    public static async Task RecordAsync(string keyPath, byte[] vaultKey, VaultMetadata metadata) =>
        await TryRecordAsync(keyPath, vaultKey, metadata);

    /// <summary>
    /// Records the vault's current state in the anchor next to the key. An anchor only moves forward: an
    /// authentic entry for a newer generation, a different journal head at the same generation or another
    /// owner is kept, unless <paramref name="allowRegression"/> ('reset-anchor') says to trust this state.
    /// Returns whether the anchor now describes this state.
    /// </summary>
    internal static async Task<bool> TryRecordAsync(string keyPath, byte[] vaultKey, VaultMetadata metadata, bool allowRegression = false)
    {
        if (string.IsNullOrWhiteSpace(keyPath))
        {
            return false;
        }

        try
        {
            string anchorPath = GetAnchorPath(keyPath);
            using FileStream? anchorLock = await AcquireLockAsync(anchorPath);
            if (anchorLock is null)
            {
                return false;
            }

            (Dictionary<string, AnchorEntry> map, MapState state) = LoadMap(anchorPath);
            if (state == MapState.Unreadable)
            {
                // Keep the damaged file for inspection instead of overwriting the anchors of other vaults.
                File.Move(anchorPath, anchorPath + ".unreadable-" + DateTimeOffset.UtcNow.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture), overwrite: true);
            }

            string key = EntryKey(metadata);
            int version = TryGetAnchorSecret(metadata, out byte[]? secret) ? CurrentVersion : OwnerPinVersion;
            if (secret is not null)
            {
                CryptographicOperations.ZeroMemory(secret);
            }

            bool signed = version >= CurrentVersion && metadata.PermissionsSigned;
            string mac = ComputeMac(version, vaultKey, metadata, key, metadata.Generation, metadata.JournalHeadHash, metadata.OwnerId, signed)!;
            if (map.TryGetValue(key, out AnchorEntry? current))
            {
                bool sameState = current.Generation == metadata.Generation
                    && string.Equals(current.JournalHeadHash ?? string.Empty, metadata.JournalHeadHash ?? string.Empty, StringComparison.Ordinal)
                    && string.Equals(current.OwnerId ?? string.Empty, metadata.OwnerId ?? string.Empty, StringComparison.OrdinalIgnoreCase)
                    && current.PermissionsSigned == signed;
                if (sameState && current.Version == version && CryptoService.FixedTimeEqualsBase64(mac, current.MacBase64))
                {
                    return true; // already current (e.g. a read-only open)
                }

                if (!allowRegression)
                {
                    bool authentic = IsAuthentic(current, vaultKey, metadata);
                    bool newer = current.Generation > metadata.Generation
                        || (current.Generation == metadata.Generation && !sameState);
                    if (authentic && newer)
                    {
                        return false; // never move an anchor back or onto a fork
                    }

                    if (authentic && current.PermissionsSigned && !signed)
                    {
                        return false; // never record that the signature checks went away
                    }

                    if (!authentic && current.Version >= CurrentVersion && version < CurrentVersion)
                    {
                        return false; // a state without the anchor secret must not replace a v3 entry
                    }
                }
            }

            map[key] = new AnchorEntry
            {
                Version = version,
                OwnerId = metadata.OwnerId,
                Generation = metadata.Generation,
                JournalHeadHash = metadata.JournalHeadHash,
                PermissionsSigned = signed,
                MacBase64 = mac,
                UpdatedUtc = DateTimeOffset.UtcNow.ToString("O")
            };

            AtomicFile.WriteAllText(anchorPath, JsonSerializer.Serialize(map, JsonOptions.Pretty), Encoding.UTF8);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or CryptographicException or FormatException)
        {
            // Anchor maintenance is best-effort and must never fail the surrounding operation.
            return false;
        }
    }

    /// <summary>
    /// Serializes the read-modify-write of the anchor file across threads and processes (two vaults opened
    /// with the same key, say). <c>null</c> when the lock is not free within a few seconds or cannot be
    /// created (a read-only key medium): the anchor is then left as it is.
    /// </summary>
    private static async Task<FileStream?> AcquireLockAsync(string anchorPath)
    {
        string lockPath = anchorPath + ".lock";
        DateTime deadline = DateTime.UtcNow + LockTimeout;
        while (true)
        {
            try
            {
                return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1,
                    OperatingSystem.IsWindows() ? FileOptions.DeleteOnClose : FileOptions.None);
            }
            catch (IOException) when (DateTime.UtcNow < deadline)
            {
                // Waits without holding a thread: the caller may be the GUI's.
                await Task.Delay(LockRetryDelay);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}
