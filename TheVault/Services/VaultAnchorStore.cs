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
/// </summary>
internal static class VaultAnchorStore
{
    private const int CurrentVersion = 2;

    public sealed class AnchorEntry
    {
        /// <summary>0/1 = legacy entry (no owner pin), 2 = owner id pinned and covered by the MAC.</summary>
        public int Version { get; set; }

        public string? OwnerId { get; set; }

        public long Generation { get; set; }

        public string? JournalHeadHash { get; set; }

        public string MacBase64 { get; set; } = string.Empty;

        public string UpdatedUtc { get; set; } = string.Empty;
    }

    private static string GetAnchorPath(string keyPath)
    {
        string directory = Path.GetDirectoryName(keyPath) ?? ".";
        string name = Path.GetFileNameWithoutExtension(keyPath);
        return Path.Combine(directory, name + ".anchors.json");
    }

    private static byte[] AnchorMacKey(byte[] vaultKey, string vaultId)
    {
        return CryptoService.DeriveSubKey(vaultKey, "TheVault.AnchorMac:v1:" + vaultId);
    }

    private static string ComputeMac(byte[] vaultKey, string vaultId, int version, long generation, string? journalHeadHash, string? ownerId)
    {
        byte[] macKey = AnchorMacKey(vaultKey, vaultId);
        try
        {
            string text = version >= CurrentVersion
                ? $"v2|{vaultId}|{generation}|{journalHeadHash ?? string.Empty}|{(ownerId ?? string.Empty).ToLowerInvariant()}"
                : $"{vaultId}|{generation}|{journalHeadHash ?? string.Empty}";
            return CryptoService.ComputeMac(macKey, Encoding.UTF8.GetBytes(text));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(macKey);
        }
    }

    private static Dictionary<string, AnchorEntry> LoadMap(string anchorPath)
    {
        try
        {
            if (!File.Exists(anchorPath))
            {
                return new Dictionary<string, AnchorEntry>(StringComparer.Ordinal);
            }

            return JsonSerializer.Deserialize<Dictionary<string, AnchorEntry>>(File.ReadAllText(anchorPath, Encoding.UTF8), JsonOptions.Pretty)
                ?? new Dictionary<string, AnchorEntry>(StringComparer.Ordinal);
        }
        catch
        {
            // An unreadable/corrupt anchor file is treated as "no anchor" (trust-on-first-use).
            return new Dictionary<string, AnchorEntry>(StringComparer.Ordinal);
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
        if (!LoadMap(anchorPath).TryGetValue(metadata.VaultId, out AnchorEntry? entry))
        {
            return; // first sight
        }

        string expectedMac = ComputeMac(vaultKey, metadata.VaultId, entry.Version, entry.Generation, entry.JournalHeadHash, entry.OwnerId);
        if (!CryptoService.FixedTimeEqualsBase64(expectedMac, entry.MacBase64))
        {
            // Tampered or stale anchor; do not block (TOFU), but make it visible.
            // The open that follows re-records the anchor from the current state (trust on first use).
            VaultOutput.Warn($"The anti-rollback anchor for this vault could not be verified ({anchorPath}). It is replaced with the current vault state, so a rollback to an older copy before this point is not detected. If you did not change the key folder, check that the vault was not restored from an older copy.");
            return;
        }

        if (entry.Version >= CurrentVersion
            && !string.Equals(entry.OwnerId ?? string.Empty, metadata.OwnerId ?? string.Empty, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"Owner key changed: the anchor next to your key pins the vault owner '{entry.OwnerId}', but the vault now names '{metadata.OwnerId}'. " +
                "Someone with the vault password may have replaced the owner key. If this change is intended, re-trust the vault with 'reset-anchor': " + anchorPath);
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
    public static void Record(string keyPath, byte[] vaultKey, VaultMetadata metadata) =>
        TryRecord(keyPath, vaultKey, metadata);

    internal static bool TryRecord(string keyPath, byte[] vaultKey, VaultMetadata metadata)
    {
        if (string.IsNullOrWhiteSpace(keyPath))
        {
            return false;
        }

        try
        {
            string anchorPath = GetAnchorPath(keyPath);
            Dictionary<string, AnchorEntry> map = LoadMap(anchorPath);

            // Skip a redundant write (e.g. on a read-only open) when the anchor is already current.
            string mac = ComputeMac(vaultKey, metadata.VaultId, CurrentVersion, metadata.Generation, metadata.JournalHeadHash, metadata.OwnerId);
            if (map.TryGetValue(metadata.VaultId, out AnchorEntry? current)
                && current.Version == CurrentVersion
                && current.Generation == metadata.Generation
                && string.Equals(current.JournalHeadHash ?? string.Empty, metadata.JournalHeadHash ?? string.Empty, StringComparison.Ordinal)
                && string.Equals(current.OwnerId ?? string.Empty, metadata.OwnerId ?? string.Empty, StringComparison.OrdinalIgnoreCase)
                && CryptoService.FixedTimeEqualsBase64(mac, current.MacBase64))
            {
                return true;
            }

            // Writing always upgrades a legacy (v1) entry to v2 and pins the owner it was verified against.
            map[metadata.VaultId] = new AnchorEntry
            {
                Version = CurrentVersion,
                OwnerId = metadata.OwnerId,
                Generation = metadata.Generation,
                JournalHeadHash = metadata.JournalHeadHash,
                MacBase64 = mac,
                UpdatedUtc = DateTimeOffset.UtcNow.ToString("O")
            };

            AtomicFile.WriteAllText(anchorPath, JsonSerializer.Serialize(map, JsonOptions.Pretty), Encoding.UTF8);
            return true;
        }
        catch
        {
            // Anchor maintenance is best-effort and must never fail the surrounding operation.
            return false;
        }
    }
}
