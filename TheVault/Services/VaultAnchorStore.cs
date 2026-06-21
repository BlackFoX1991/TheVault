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
/// </summary>
internal static class VaultAnchorStore
{
    public sealed class AnchorEntry
    {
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

    private static string ComputeMac(byte[] vaultKey, string vaultId, long generation, string? journalHeadHash)
    {
        byte[] macKey = AnchorMacKey(vaultKey, vaultId);
        try
        {
            byte[] message = Encoding.UTF8.GetBytes($"{vaultId}|{generation}|{journalHeadHash ?? string.Empty}");
            return CryptoService.ComputeMac(macKey, message);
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

        string expectedMac = ComputeMac(vaultKey, metadata.VaultId, entry.Generation, entry.JournalHeadHash);
        if (!CryptoService.FixedTimeEqualsBase64(expectedMac, entry.MacBase64))
        {
            // Tampered or stale anchor; do not block (TOFU), but make it visible.
            VaultOutput.Write($"WARNING: anti-rollback anchor for this vault is unverifiable and was ignored ({anchorPath}).");
            return;
        }

        if (metadata.Generation < entry.Generation)
        {
            throw new InvalidDataException(
                $"Rollback detected: the vault is at generation {metadata.Generation} but the anchor next to the key recorded {entry.Generation}. " +
                "The vault folder may have been restored from an older copy. If this is intentional, delete the anchor file to re-trust: " + anchorPath);
        }

        if (metadata.Generation == entry.Generation
            && !string.Equals(metadata.JournalHeadHash ?? string.Empty, entry.JournalHeadHash ?? string.Empty, StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                "Rollback/fork detected: the vault is at the anchored generation but its journal head differs from the anchor next to the key. " +
                "If this is intentional, delete the anchor file to re-trust: " + anchorPath);
        }
    }

    /// <summary>Records the vault's current generation in the anchor next to the key. Best-effort: any
    /// failure (e.g. a read-only key medium) is swallowed so it never breaks an operation.</summary>
    public static void Record(string keyPath, byte[] vaultKey, VaultMetadata metadata)
    {
        if (string.IsNullOrWhiteSpace(keyPath))
        {
            return;
        }

        try
        {
            string anchorPath = GetAnchorPath(keyPath);
            Dictionary<string, AnchorEntry> map = LoadMap(anchorPath);

            // Skip a redundant write (e.g. on a read-only open) when the anchor is already current.
            if (map.TryGetValue(metadata.VaultId, out AnchorEntry? current)
                && current.Generation == metadata.Generation
                && string.Equals(current.JournalHeadHash ?? string.Empty, metadata.JournalHeadHash ?? string.Empty, StringComparison.Ordinal)
                && CryptoService.FixedTimeEqualsBase64(ComputeMac(vaultKey, metadata.VaultId, metadata.Generation, metadata.JournalHeadHash), current.MacBase64))
            {
                return;
            }

            map[metadata.VaultId] = new AnchorEntry
            {
                Generation = metadata.Generation,
                JournalHeadHash = metadata.JournalHeadHash,
                MacBase64 = ComputeMac(vaultKey, metadata.VaultId, metadata.Generation, metadata.JournalHeadHash),
                UpdatedUtc = DateTimeOffset.UtcNow.ToString("O")
            };

            AtomicFile.WriteAllText(anchorPath, JsonSerializer.Serialize(map, JsonOptions.Pretty), Encoding.UTF8);
        }
        catch
        {
            // Anchor maintenance is best-effort and must never fail the surrounding operation.
        }
    }
}
