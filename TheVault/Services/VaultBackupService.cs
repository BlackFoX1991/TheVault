using System.Globalization;
using System.Text.Json.Serialization;

namespace TheVault.Services;

/// <summary>
/// Incremental backups of a vault folder. A backup needs no password: it copies the encrypted files as
/// they are, so a backup is exactly as confidential as the vault itself.
///
/// <para>Layout under <c>&lt;target&gt;\TheVault-Backup\&lt;vault id&gt;\</c>:
/// <c>store\&lt;xx&gt;\&lt;sha256&gt;</c> holds every file content once (objects and state files are never
/// changed in place, so most of them are stored by the first backup only);
/// <c>journal\&lt;copy&gt;</c> holds a growing copy of each journal file (append-only, so a later backup only
/// appends the new bytes); <c>sets\&lt;id&gt;.json</c> lists, per backup, every file with its hash and the
/// length of each journal. A set is written last, so a backup that is cut off leaves no half set behind.</para>
///
/// <para>Older backups are thinned out: every backup of the last 7 days is kept, then the newest of each
/// week for 4 more weeks and the newest of each month for 12 months. The newest backup is always kept.</para>
/// </summary>
public static class VaultBackupService
{
    public const string RootFolderName = "TheVault-Backup";

    private const int SetFormat = 1;
    private const string StoreFolder = "store";
    private const string JournalFolder = "journal";
    private const string SetsFolder = "sets";
    private const string SetIdFormat = "yyyyMMdd-HHmmss";
    private const string TempMarker = ".tmp-";
    private const string ScrubCursorFile = "scrub-cursor";
    // Each backup re-reads this share of the stored copies it relies on (within the limits below), so a
    // complete pass over the store takes about this many backups.
    private const int ScrubCycle = 16;
    private const long ScrubMinBytes = 64L << 20;
    private const long ScrubMaxBytes = 4L << 30;
    private static readonly TimeSpan LockRetryDelay = TimeSpan.FromMilliseconds(100);
    private static readonly JsonSerializerOptions KeyContainerJson = new(JsonOptions.Pretty)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    // --- Backup ----------------------------------------------------------------------------------

    /// <summary>
    /// Backs up the vault at <paramref name="vaultPath"/> into <paramref name="target"/>. Holds the vault's
    /// read lock throughout, so no write can change the vault while it is copied. The generation of
    /// <paramref name="knownState"/> (from an open session) is recorded for display when <c>vault.json</c>
    /// still is the state it was read from.
    /// <para>Files the vault never changes in place (objects, layout-2 state files) that the previous backup
    /// saw with the same size and time stamp are taken over from it without being read again, and a copy
    /// already in the store is trusted when its length matches. So a backup reads what changed, not the whole
    /// vault, and keeps the vault locked only that long. It also re-reads a share of the stored copies (see
    /// <see cref="ScrubStoreAsync"/>), so a copy the backup medium damaged is replaced within a few backups.
    /// <paramref name="fullCheck"/> reads and hashes every
    /// file and every stored copy again (a damaged copy is then replaced); <c>backup-verify</c> checks the
    /// copies without touching the vault.</para>
    /// </summary>
    public static async Task<VaultBackupResult> BackupAsync(string vaultPath, string target, IProgress<VaultOperationProgress>? progress = null,
        CancellationToken cancellationToken = default, VaultStateStamp? knownState = null, bool fullCheck = false)
    {
        vaultPath = Path.GetFullPath(vaultPath);
        target = Path.GetFullPath(target);
        if (IsSameOrInside(target, vaultPath))
            throw new InvalidOperationException("The backup target must not be inside the vault folder.");

        IAsyncDisposable? access = await VaultService.AcquireVaultReadAsync(vaultPath, cancellationToken);
        try
        {
            VaultMetadata metadata = await ReadMetadataAsync(vaultPath, cancellationToken);
            string vaultId = metadata.VaultId;
            long? generation = knownState is not null && string.Equals(knownState.MetadataMac, metadata.MetadataMacBase64, StringComparison.Ordinal)
                ? knownState.Generation
                : null;
            string root = Path.Combine(target, RootFolderName, vaultId);
            Directory.CreateDirectory(root);
            using FileStream folderLock = await LockFolderAsync(root, cancellationToken);
            DeleteTempFiles(root);

            List<string> setIds = ListSetIds(root);
            BackupSetDocument? previous = setIds.Count == 0 ? null : await ReadSetAsync(root, setIds[^1], cancellationToken);
            List<(string Relative, FileInfo Info)> files = await EnumerateVaultFilesAsync(vaultPath, metadata, cancellationToken);
            var regular = files.Where(file => !IsJournal(file.Relative)).ToList();
            var journals = files.Where(file => IsJournal(file.Relative)).ToList();
            long totalBytes = files.Sum(file => file.Info.Length);

            DateTimeOffset now = VaultService.UtcNow;
            var set = new BackupSetDocument
            {
                Id = NewSetId(now, setIds),
                VaultId = vaultId,
                CreatedUtc = now.ToString("O", CultureInfo.InvariantCulture),
                Machine = Environment.MachineName,
                Generation = generation
            };

            int filesAdded = 0;
            long bytesAdded = 0, done = 0;
            var previousFiles = new Dictionary<string, BackupFileEntry>(StringComparer.Ordinal);
            foreach (BackupFileEntry file in previous?.Files ?? [])
                previousFiles.TryAdd(file.Path, file);
            foreach ((string relative, FileInfo info) in regular)
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(new VaultOperationProgress("Backing up", relative, done, totalBytes, "bytes"));
                previousFiles.TryGetValue(relative, out BackupFileEntry? before);
                (string sha, bool added) = await StoreAsync(root, relative, info, fullCheck ? null : before, fullCheck, cancellationToken);
                set.Files.Add(new BackupFileEntry { Path = relative, Sha256 = sha, Size = info.Length, ModifiedTicks = info.LastWriteTimeUtc.Ticks });
                if (added)
                {
                    filesAdded++;
                    bytesAdded += info.Length;
                }
                done += info.Length;
            }

            var previousJournals = (previous?.Journals ?? []).ToDictionary(journal => journal.Path, StringComparer.OrdinalIgnoreCase);
            foreach ((string relative, FileInfo info) in journals)
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(new VaultOperationProgress("Backing up", relative, done, totalBytes, "bytes"));
                previousJournals.TryGetValue(relative, out BackupJournalEntry? before);
                (BackupJournalEntry entry, long appended) = await CopyJournalAsync(root, relative, info.FullName, before, cancellationToken);
                set.Journals.Add(entry);
                bytesAdded += appended;
                done += info.Length;
            }

            set.AddedBytes = bytesAdded;
            await WriteSetAsync(root, set, cancellationToken);
            IReadOnlyList<string> removed = [];
            try { removed = await PruneAsync(root, [.. setIds, set.Id], now, CancellationToken.None); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
            {
                VaultOutput.Warn("The backup was written, but older backup data could not be cleaned up: " + ex.Message);
            }
            // The rotating check reads only the backup medium: writers need not wait for it.
            await access.DisposeAsync();
            access = null;
            if (!fullCheck)
            {
                List<BackupFileEntry> damaged = await ScrubStoreAsync(root, set.Files, progress, cancellationToken);
                if (damaged.Count > 0)
                {
                    // Locks are always taken vault first, backup folder second.
                    folderLock.Dispose();
                    await RepairStoredCopiesAsync(root, vaultPath, damaged, cancellationToken);
                }
            }
            progress?.Report(new VaultOperationProgress("Backup complete", null, totalBytes, totalBytes, "bytes"));
            return new VaultBackupResult(ToSummary(set), root, filesAdded, bytesAdded, removed);
        }
        finally
        {
            if (access is not null)
                await access.DisposeAsync();
        }
    }

    // --- Listing ---------------------------------------------------------------------------------

    /// <summary>The vault ids that have backups under <paramref name="target"/>.</summary>
    public static IReadOnlyList<string> ListVaults(string target)
    {
        string backups = Path.Combine(Path.GetFullPath(target), RootFolderName);
        return Directory.Exists(backups)
            ? Directory.EnumerateDirectories(backups).Where(dir => Directory.Exists(Path.Combine(dir, SetsFolder)))
                .Select(dir => Path.GetFileName(dir)!).Order(StringComparer.Ordinal).ToList()
            : [];
    }

    /// <summary>The backups of one vault, oldest first. <paramref name="vaultId"/> may be omitted when
    /// <paramref name="target"/> holds backups of one vault only.</summary>
    public static async Task<IReadOnlyList<VaultBackupSet>> ListAsync(string target, string? vaultId = null, CancellationToken cancellationToken = default)
    {
        string root = ResolveRoot(target, vaultId);
        var sets = new List<VaultBackupSet>();
        foreach (string id in ListSetIds(root))
        {
            try
            {
                sets.Add(ToSummary(await ReadSetAsync(root, id, cancellationToken)));
            }
            catch (FileNotFoundException)
            {
                // Removed by a backup that thinned out older ones while we listed.
            }
        }
        return sets;
    }

    // --- Verification ----------------------------------------------------------------------------

    /// <summary>
    /// Checks that every file of a backup (the newest unless <paramref name="setId"/> names one) is present
    /// and unchanged. Needs no password; the contents stay encrypted.
    /// </summary>
    public static async Task<VaultBackupVerification> VerifyAsync(string target, string? vaultId = null, string? setId = null,
        IProgress<VaultOperationProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        string root = ResolveRoot(target, vaultId);
        // A backup running at the same time may thin out older sets and their files.
        using FileStream folderLock = await LockFolderAsync(root, cancellationToken);
        BackupSetDocument set = await ReadSetAsync(root, ResolveSetId(root, setId), cancellationToken);
        return await VerifySetAsync(root, set, progress, cancellationToken);
    }

    /// <summary>
    /// <see cref="VerifyAsync"/>, then - when the backup is whole - <see cref="MaterializeAsync"/> of the same
    /// set into <paramref name="destination"/>, under one lock of the backup folder: a backup running
    /// meanwhile cannot thin out the set between the check and the copy (<c>backup-verify --deep</c>).
    /// </summary>
    internal static async Task<VaultBackupVerification> VerifyAndMaterializeAsync(string target, string? vaultId, string? setId,
        string destination, IProgress<VaultOperationProgress>? progress, CancellationToken cancellationToken)
    {
        string root = ResolveRoot(target, vaultId);
        using FileStream folderLock = await LockFolderAsync(root, cancellationToken);
        BackupSetDocument set = await ReadSetAsync(root, ResolveSetId(root, setId), cancellationToken);
        VaultBackupVerification result = await VerifySetAsync(root, set, progress, cancellationToken);
        if (result.IsValid)
            await MaterializeSetAsync(root, set, destination, progress, cancellationToken);
        return result;
    }

    private static async Task<VaultBackupVerification> VerifySetAsync(string root, BackupSetDocument set,
        IProgress<VaultOperationProgress>? progress, CancellationToken cancellationToken)
    {
        var problems = new List<string>();
        long total = set.Files.Sum(file => file.Size) + set.Journals.Sum(journal => journal.Length), done = 0;
        foreach (BackupFileEntry file in set.Files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new VaultOperationProgress("Checking backup", file.Path, done, total, "bytes"));
            string stored = StorePath(root, file.Sha256);
            if (!File.Exists(stored))
                problems.Add("Missing: " + file.Path);
            else if (new FileInfo(stored).Length != file.Size || !string.Equals(await HashFileAsync(stored, null, cancellationToken), file.Sha256, StringComparison.OrdinalIgnoreCase))
                problems.Add("Damaged: " + file.Path);
            done += file.Size;
        }
        foreach (BackupJournalEntry journal in set.Journals)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new VaultOperationProgress("Checking backup", journal.Path, done, total, "bytes"));
            string copy = JournalCopyPath(root, journal.Copy);
            if (!File.Exists(copy) || new FileInfo(copy).Length < journal.Length)
                problems.Add("Missing: " + journal.Path);
            else if (!string.Equals(await HashFileAsync(copy, journal.Length, cancellationToken), journal.Sha256, StringComparison.OrdinalIgnoreCase))
                problems.Add("Damaged: " + journal.Path);
            done += journal.Length;
        }
        return new VaultBackupVerification(ToSummary(set), set.Files.Count + set.Journals.Count, problems);
    }

    // --- Restore ---------------------------------------------------------------------------------

    internal static void EnsureOutsideBackup(string target, string? vaultId, string destination) =>
        EnsureOutsideBackupRoot(ResolveRoot(target, vaultId), destination);

    private static void EnsureOutsideBackupRoot(string root, string destination)
    {
        if (IsSameOrInside(destination, root))
            throw new InvalidOperationException("A backup cannot be restored into the backup folder.");
    }

    /// <summary>
    /// Writes the files of a backup into <paramref name="destination"/>, which must not exist yet or be an
    /// empty folder; an existing vault is never overwritten. Every file is checked against its hash while it
    /// is copied. On failure, the files written so far are removed again.
    /// </summary>
    internal static async Task<VaultBackupSet> MaterializeAsync(string target, string? vaultId, string? setId, string destination,
        IProgress<VaultOperationProgress>? progress, CancellationToken cancellationToken)
    {
        string root = ResolveRoot(target, vaultId);
        // A backup running at the same time may thin out older sets and their files.
        using FileStream folderLock = await LockFolderAsync(root, cancellationToken);
        BackupSetDocument set = await ReadSetAsync(root, ResolveSetId(root, setId), cancellationToken);
        await MaterializeSetAsync(root, set, destination, progress, cancellationToken);
        return ToSummary(set);
    }

    private static async Task MaterializeSetAsync(string root, BackupSetDocument set, string destination,
        IProgress<VaultOperationProgress>? progress, CancellationToken cancellationToken)
    {
        destination = Path.GetFullPath(destination);
        bool created = !Directory.Exists(destination);
        if (!created && Directory.EnumerateFileSystemEntries(destination).Any())
            throw new InvalidOperationException("A backup can only be restored into a new or empty folder: " + destination);
        EnsureOutsideBackupRoot(root, destination);

        Directory.CreateDirectory(destination);
        try
        {
            long total = set.Files.Sum(file => file.Size) + set.Journals.Sum(journal => journal.Length), done = 0;
            foreach (BackupFileEntry file in set.Files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(new VaultOperationProgress("Restoring backup", file.Path, done, total, "bytes"));
                string stored = StorePath(root, file.Sha256);
                if (!File.Exists(stored) || new FileInfo(stored).Length != file.Size)
                    throw new InvalidDataException("The backup file is missing or has the wrong length: " + file.Path);
                await CopyCheckedAsync(stored, DestinationPath(destination, file.Path), file.Size, file.Sha256, file.Path, cancellationToken);
                done += file.Size;
            }
            foreach (BackupJournalEntry journal in set.Journals)
            {
                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(new VaultOperationProgress("Restoring backup", journal.Path, done, total, "bytes"));
                string copy = JournalCopyPath(root, journal.Copy);
                if (!File.Exists(copy) || new FileInfo(copy).Length < journal.Length)
                    throw new InvalidDataException("The backup is incomplete; the journal is missing or too short: " + journal.Path);
                await CopyCheckedAsync(copy, DestinationPath(destination, journal.Path), journal.Length, journal.Sha256, journal.Path, cancellationToken);
                done += journal.Length;
            }
        }
        catch
        {
            TryClear(destination, created);
            throw;
        }
    }

    // --- Retention -------------------------------------------------------------------------------

    /// <summary>
    /// Which backups to keep (<paramref name="ids"/> oldest first): all of the last 7 days, the newest per
    /// week for 4 more weeks, the newest per month for 12 months, and always the newest one.
    /// </summary>
    internal static HashSet<string> SelectKept(IReadOnlyList<string> ids, DateTimeOffset now)
    {
        var dated = ids.Select(id => (Id: id, Time: ParseSetTime(id))).Where(set => set.Time is not null)
            .Select(set => (set.Id, Time: set.Time!.Value)).OrderByDescending(set => set.Time).ToList();
        var kept = new HashSet<string>(StringComparer.Ordinal);
        if (dated.Count > 0)
            kept.Add(dated[0].Id);
        // Newest first: the first backup seen in a week or month is the newest of it.
        var weeks = new HashSet<string>(StringComparer.Ordinal);
        var months = new HashSet<string>(StringComparer.Ordinal);
        foreach ((string id, DateTimeOffset time) in dated)
        {
            TimeSpan age = now - time;
            string week = ISOWeek.GetYear(time.UtcDateTime) + "-W" + ISOWeek.GetWeekOfYear(time.UtcDateTime);
            string month = time.UtcDateTime.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            bool newestOfWeek = weeks.Add(week);
            bool newestOfMonth = months.Add(month);
            if (age <= TimeSpan.FromDays(7)
                || (newestOfWeek && age <= TimeSpan.FromDays(7 + 4 * 7))
                || (newestOfMonth && age <= TimeSpan.FromDays(365)))
            {
                kept.Add(id);
            }
        }
        // Unparsable names are not ours to judge; keep them.
        kept.UnionWith(ids.Where(id => ParseSetTime(id) is null));
        return kept;
    }

    private static async Task<IReadOnlyList<string>> PruneAsync(string root, IReadOnlyList<string> ids, DateTimeOffset now, CancellationToken cancellationToken)
    {
        HashSet<string> kept = SelectKept(ids, now);
        List<string> removed = ids.Where(id => !kept.Contains(id)).ToList();
        foreach (string id in removed)
            File.Delete(SetPath(root, id));
        if (removed.Count == 0)
            return removed;

        var hashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var copies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string id in ListSetIds(root))
        {
            BackupSetDocument set = await ReadSetAsync(root, id, cancellationToken);
            hashes.UnionWith(set.Files.Select(file => file.Sha256));
            copies.UnionWith(set.Journals.Select(journal => journal.Copy));
        }
        string store = Path.Combine(root, StoreFolder);
        if (Directory.Exists(store))
        {
            foreach (string file in Directory.EnumerateFiles(store, "*", SearchOption.AllDirectories).ToList())
            {
                if (!hashes.Contains(Path.GetFileName(file)))
                    File.Delete(file);
            }
        }
        string journals = Path.Combine(root, JournalFolder);
        if (Directory.Exists(journals))
        {
            foreach (string file in Directory.EnumerateFiles(journals).ToList())
            {
                if (!copies.Contains(Path.GetFileName(file)))
                    File.Delete(file);
            }
        }
        return removed;
    }

    // --- Files -----------------------------------------------------------------------------------

    private static async Task<List<(string Relative, FileInfo Info)>> EnumerateVaultFilesAsync(
        string vaultPath, VaultMetadata metadata, CancellationToken cancellationToken)
    {
        var files = new List<(string, FileInfo)>();
        AddRequired("vault.json");
        AddRequired(metadata.IndexFile);
        AddFolder("objects", VaultObjectStorageService.IsObjectFileName);
        AddFolder("segments", name => name.EndsWith(".seg", StringComparison.Ordinal)
            && (VaultNodeStore.IsLegacySegmentHash(name[..^4]) || IsTaggedFileName(name, ".seg", 64)));
        AddFolder(VaultService.HistoryFolder, name => IsTaggedFileName(name, ".rec", 32));
        AddFolder(VaultService.TrashFolder, name => IsTaggedFileName(name, ".rec", 32));
        AddFolder("journal", name => VaultJournalStore.IsValidJournalFileName("journal/" + name));

        string keys = Path.Combine(vaultPath, "keys");
        if (Directory.Exists(keys) && !IsLink(keys))
        {
            var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
            foreach (string path in Directory.EnumerateFiles(keys, "*", options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Path.GetFileName(path).Contains(TempMarker, StringComparison.OrdinalIgnoreCase)
                    || await ReadBackupKeyContainerAsync(path, cancellationToken) is not { } key)
                    continue;

                Add(path);
                string sidecar = CryptoService.GetPublicKeySidecarPath(path);
                if (File.Exists(sidecar) && !IsLink(sidecar) && new FileInfo(sidecar).Length <= 64 * 1024
                    && string.Equals((await File.ReadAllTextAsync(sidecar, cancellationToken)).Trim(), key.PublicPem.Trim(), StringComparison.Ordinal))
                    Add(sidecar);
            }
        }
        return files.OrderBy(file => file.Item1, StringComparer.Ordinal).ToList();

        void AddRequired(string relative)
        {
            string path = Path.Combine(vaultPath, relative);
            if (!File.Exists(path) || IsLink(path))
                throw new InvalidDataException("A required vault file is missing or is a link: " + relative);
            Add(path);
        }

        void AddFolder(string relative, Func<string, bool> matches)
        {
            string folder = Path.Combine(vaultPath, relative);
            if (!Directory.Exists(folder))
                return;
            if (IsLink(folder))
                throw new InvalidDataException("A vault storage folder is a link: " + relative);

            var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };
            foreach (string path in Directory.EnumerateFiles(folder, "*", options))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (matches(Path.GetFileName(path)))
                    Add(path);
            }
        }

        void Add(string path) => files.Add((Path.GetRelativePath(vaultPath, path).Replace('\\', '/'), new FileInfo(path)));
    }

    private static bool IsLink(string path) => File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);

    private static bool IsTaggedFileName(string name, string extension, int stemLength) =>
        name.Length == stemLength + 1 + 32 + extension.Length
        && name.EndsWith(extension, StringComparison.Ordinal)
        && name[stemLength] == '-'
        && name[..stemLength].All(char.IsAsciiHexDigitLower)
        && name.Substring(stemLength + 1, 32).All(char.IsAsciiHexDigitLower);

    private static async Task<EncryptedKeyContainer?> ReadBackupKeyContainerAsync(string path, CancellationToken cancellationToken)
    {
        // The supported encrypted key containers are small. Avoid parsing arbitrary large files under keys/.
        if (new FileInfo(path).Length > 64 * 1024)
            return null;
        try
        {
            await using FileStream stream = OpenRead(path);
            EncryptedKeyContainer? key = await JsonSerializer.DeserializeAsync<EncryptedKeyContainer>(stream, KeyContainerJson, cancellationToken);
            return key is { Format: "TheVault.KeyContainer", Kdf.SaltBase64.Length: > 0, PublicPem.Length: > 0,
                    PrivateKey.NonceBase64.Length: > 0, PrivateKey.TagBase64.Length: > 0, PrivateKey.CipherBase64.Length: > 0 }
                && (key.Version, key.KeyType) is (1, "RSA") or (2, "ML-KEM-768+ML-DSA-65")
                && !key.PublicPem.Contains("PRIVATE KEY", StringComparison.Ordinal)
                ? key : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool IsJournal(string relative) => relative.StartsWith("journal/", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether the vault never rewrites <paramref name="relative"/> in place: file objects and the layout-2
    /// state files, whose names change with their content. <c>vault.json</c>, key files, the layout-1 index
    /// and layout-1 segments are rewritten under the same name.
    /// </summary>
    private static bool IsImmutableVaultFile(string relative)
    {
        string name = relative[(relative.LastIndexOf('/') + 1)..];
        return relative.StartsWith("objects/", StringComparison.Ordinal)
            || relative.StartsWith(VaultService.HistoryFolder + "/", StringComparison.Ordinal)
            || relative.StartsWith(VaultService.TrashFolder + "/", StringComparison.Ordinal)
            || (relative.StartsWith("segments/", StringComparison.Ordinal) && name.Contains('-'))
            || (!relative.Contains('/') && name.StartsWith("index-", StringComparison.Ordinal));
    }

    /// <summary>
    /// Re-reads a share of the stored copies the new backup relies on, continuing where the last backup
    /// stopped, so a copy the backup medium damaged (a bad sector, bit rot) is found within a few backups
    /// and not only by <c>backup-verify</c>. Runs after the backup is written, with the vault unlocked, and
    /// returns the damaged copies. It never fails the backup: a cancellation or an error ends it early.
    /// </summary>
    private static async Task<List<BackupFileEntry>> ScrubStoreAsync(string root, IReadOnlyList<BackupFileEntry> entries,
        IProgress<VaultOperationProgress>? progress, CancellationToken cancellationToken)
    {
        var damaged = new List<BackupFileEntry>();
        try
        {
            await ScrubStoreCoreAsync(root, entries, damaged, progress, cancellationToken);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            VaultOutput.Warn("The backup was written, but checking the stored copies stopped: " + ex.Message);
        }
        return damaged;
    }

    private static async Task ScrubStoreCoreAsync(string root, IReadOnlyList<BackupFileEntry> entries, List<BackupFileEntry> damaged,
        IProgress<VaultOperationProgress>? progress, CancellationToken cancellationToken)
    {
        List<BackupFileEntry> copies = entries.GroupBy(entry => entry.Sha256, StringComparer.Ordinal).Select(group => group.First())
            .OrderBy(entry => entry.Sha256, StringComparer.Ordinal).ToList();
        if (copies.Count == 0)
            return;

        long total = copies.Sum(entry => entry.Size);
        long budget = Math.Min(total, Math.Clamp(total / ScrubCycle, ScrubMinBytes, ScrubMaxBytes));
        string cursorPath = Path.Combine(root, ScrubCursorFile);
        string cursor = "";
        try { cursor = File.Exists(cursorPath) ? (await File.ReadAllTextAsync(cursorPath, cancellationToken)).Trim() : ""; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        int start = Math.Max(0, copies.FindIndex(entry => string.CompareOrdinal(entry.Sha256, cursor) > 0));

        long checkedBytes = 0;
        string last = cursor;
        try
        {
            for (int i = 0; i < copies.Count && (checkedBytes < budget || i == 0); i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                BackupFileEntry entry = copies[(start + i) % copies.Count];
                progress?.Report(new VaultOperationProgress("Checking backup copies", entry.Path, checkedBytes, budget, "bytes"));
                string stored = StorePath(root, entry.Sha256);
                bool intact = File.Exists(stored) && new FileInfo(stored).Length == entry.Size
                    && string.Equals(await HashFileAsync(stored, null, cancellationToken), entry.Sha256, StringComparison.Ordinal);
                if (!intact)
                    damaged.Add(entry);

                checkedBytes += entry.Size;
                last = entry.Sha256;
            }
        }
        finally
        {
            try { AtomicFile.WriteAllText(cursorPath, last, System.Text.Encoding.UTF8); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Writes damaged stored copies again from the vault files that still have the content the
    /// copies should hold. Takes the vault's read lock, then the backup folder's, like a backup.</summary>
    private static async Task RepairStoredCopiesAsync(string root, string vaultPath, IReadOnlyList<BackupFileEntry> damaged,
        CancellationToken cancellationToken)
    {
        try
        {
            await using IAsyncDisposable access = await VaultService.AcquireVaultReadAsync(vaultPath, cancellationToken);
            using FileStream folderLock = await LockFolderAsync(root, cancellationToken);
            foreach (BackupFileEntry entry in damaged)
            {
                var source = new FileInfo(Path.Combine(vaultPath, entry.Path.Replace('/', Path.DirectorySeparatorChar)));
                string? sha = null;
                if (source.Exists && source.Length == entry.Size)
                    (sha, _) = await StoreAsync(root, entry.Path, source, null, fullCheck: true, cancellationToken);
                if (string.Equals(sha, entry.Sha256, StringComparison.Ordinal))
                    VaultOutput.Warn($"The backup copy of {entry.Path} was damaged and has been written again; older backups that share it are whole again.");
                else
                    VaultOutput.Warn($"The backup copy of {entry.Path} is damaged, and the vault file has changed since. Backups that hold this version of it cannot restore it.");
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            VaultOutput.Warn("The backup was written, but a damaged stored copy could not be replaced: " + ex.Message);
        }
    }

    /// <summary>
    /// Puts <paramref name="source"/> into the content-addressed store. A file the vault never rewrites that
    /// <paramref name="before"/> (the previous backup) saw with the same size and time stamp is taken over
    /// without reading it. A copy already in the store is trusted when its length matches, unless
    /// <paramref name="fullCheck"/> asks to hash it (a damaged copy is then written again).
    /// </summary>
    private static async Task<(string Sha256, bool Added)> StoreAsync(string root, string relative, FileInfo source, BackupFileEntry? before,
        bool fullCheck, CancellationToken cancellationToken)
    {
        if (before is not null && IsImmutableVaultFile(relative) && before.Size == source.Length
            && before.ModifiedTicks == source.LastWriteTimeUtc.Ticks && before.Sha256.Length == 64)
        {
            string known = StorePath(root, before.Sha256);
            if (File.Exists(known) && new FileInfo(known).Length == source.Length)
                return (before.Sha256, false);
        }

        await using FileStream input = OpenRead(source.FullName);
        if (input.Length != source.Length)
            throw new IOException("The vault file changed during backup: " + source.Name);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        string sha = await HashPrefixAsync(input, hash, input.Length, cancellationToken);
        string stored = StorePath(root, sha);
        if (File.Exists(stored) && new FileInfo(stored).Length == input.Length
            && (!fullCheck || string.Equals(await HashFileAsync(stored, null, cancellationToken), sha, StringComparison.Ordinal)))
            return (sha, false);

        string temp = Path.Combine(root, StoreFolder, "incoming" + TempMarker + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.GetDirectoryName(temp)!);
        try
        {
            input.Position = 0;
            await using (FileStream output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, FileOptions.Asynchronous))
            {
                string copied = await CopyHashingAsync(input, output, input.Length, cancellationToken);
                if (!string.Equals(copied, sha, StringComparison.Ordinal))
                    throw new IOException("The vault file changed during backup: " + source.Name);
                output.Flush(flushToDisk: true);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(stored)!);
            File.Move(temp, stored, overwrite: true);
            return (sha, true);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    /// <summary>
    /// Brings the backup copy of one journal file up to date. The journal only ever grows, so when the copy
    /// is still a prefix of the file, only the new bytes are appended; otherwise (a journal rewritten by a
    /// repair, say) a new copy is started. Returns the set entry and the number of bytes written.
    /// </summary>
    private static async Task<(BackupJournalEntry Entry, long Written)> CopyJournalAsync(string root, string relative, string source,
        BackupJournalEntry? before, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.Combine(root, JournalFolder));
        await using FileStream input = OpenRead(source);
        long length = input.Length;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        if (before is not null && before.Length <= length && File.Exists(JournalCopyPath(root, before.Copy))
            && new FileInfo(JournalCopyPath(root, before.Copy)).Length == before.Length)
        {
            string prefix = await HashPrefixAsync(input, hash, before.Length, cancellationToken);
            string copyPath = JournalCopyPath(root, before.Copy);
            if (string.Equals(prefix, before.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                await using FileStream copy = new FileStream(copyPath, FileMode.Open, FileAccess.ReadWrite, FileShare.Read, 1 << 16, FileOptions.Asynchronous);
                if (copy.Length == before.Length)
                {
                    using var targetHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    string targetPrefix = await HashPrefixAsync(copy, targetHash, before.Length, cancellationToken);
                    if (string.Equals(targetPrefix, prefix, StringComparison.Ordinal))
                    {
                        string sha = await CopyHashingAsync(input, copy, length - before.Length, cancellationToken, hash);
                        copy.Flush(flushToDisk: true);
                        return (new BackupJournalEntry { Path = relative, Copy = before.Copy, Length = length, Sha256 = sha }, length - before.Length);
                    }
                }
            }
            input.Seek(0, SeekOrigin.Begin);
            hash.GetHashAndReset();
        }

        string name = Path.GetFileName(relative) + "-" + Guid.NewGuid().ToString("N");
        string destination = JournalCopyPath(root, name);
        bool created = false;
        try
        {
            await using var copy = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, FileOptions.Asynchronous);
            created = true;
            string sha = await CopyHashingAsync(input, copy, length, cancellationToken, hash);
            copy.Flush(flushToDisk: true);
            return (new BackupJournalEntry { Path = relative, Copy = name, Length = length, Sha256 = sha }, length);
        }
        catch
        {
            if (created)
                TryDelete(destination);
            throw;
        }
    }

    private static async Task<string> HashPrefixAsync(FileStream input, IncrementalHash hash, long length, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[1 << 16];
        long left = length;
        while (left > 0)
        {
            int read = await input.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, left)), cancellationToken);
            if (read == 0)
                throw new EndOfStreamException();
            hash.AppendData(buffer, 0, read);
            left -= read;
        }
        return Convert.ToHexString(hash.GetCurrentHash()).ToLowerInvariant();
    }

    /// <summary>Copies up to <paramref name="count"/> bytes and returns the SHA-256 of everything hashed
    /// into <paramref name="hash"/> (a fresh hash unless one is passed in).</summary>
    private static async Task<string> CopyHashingAsync(Stream input, Stream output, long count, CancellationToken cancellationToken, IncrementalHash? hash = null)
    {
        using IncrementalHash? own = hash is null ? IncrementalHash.CreateHash(HashAlgorithmName.SHA256) : null;
        IncrementalHash h = hash ?? own!;
        byte[] buffer = new byte[1 << 16];
        long left = count;
        while (left > 0)
        {
            int read = await input.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, left)), cancellationToken);
            if (read == 0)
            {
                if (count == long.MaxValue)
                    break;
                throw new EndOfStreamException();
            }
            h.AppendData(buffer, 0, read);
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            left -= read;
        }
        return Convert.ToHexString(h.GetCurrentHash()).ToLowerInvariant();
    }

    private static async Task<string> HashFileAsync(string path, long? length, CancellationToken cancellationToken)
    {
        await using FileStream input = OpenBackupRead(path);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        return await HashPrefixAsync(input, hash, length ?? input.Length, cancellationToken);
    }

    private static async Task CopyCheckedAsync(string source, string destination, long length, string sha256, string label, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        await using FileStream input = OpenBackupRead(source);
        string actual;
        await using (FileStream output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, FileOptions.Asynchronous))
        {
            actual = await CopyHashingAsync(input, output, length, cancellationToken);
            output.Flush(flushToDisk: true);
        }
        if (!string.Equals(actual, sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The backup is damaged: " + label);
    }

    // --- Sets and paths --------------------------------------------------------------------------

    private static string ResolveRoot(string target, string? vaultId)
    {
        target = Path.GetFullPath(target);
        if (!string.IsNullOrWhiteSpace(vaultId))
        {
            string root = Path.Combine(target, RootFolderName, vaultId);
            return Directory.Exists(Path.Combine(root, SetsFolder))
                ? root
                : throw new DirectoryNotFoundException($"No backups of vault {vaultId} under {target}.");
        }
        IReadOnlyList<string> vaults = ListVaults(target);
        return vaults.Count switch
        {
            1 => Path.Combine(target, RootFolderName, vaults[0]),
            0 => throw new DirectoryNotFoundException("No vault backups found under " + target),
            _ => throw new InvalidOperationException("Backups of several vaults are stored there; choose one: " + string.Join(", ", vaults))
        };
    }

    private static string ResolveSetId(string root, string? setId)
    {
        List<string> ids = ListSetIds(root);
        if (string.IsNullOrWhiteSpace(setId))
            return ids.Count > 0 ? ids[^1] : throw new InvalidOperationException("There is no backup yet.");
        return ids.Contains(setId, StringComparer.Ordinal) ? setId : throw new InvalidOperationException("No backup named " + setId);
    }

    private static List<string> ListSetIds(string root)
    {
        string sets = Path.Combine(root, SetsFolder);
        return Directory.Exists(sets)
            ? Directory.EnumerateFiles(sets, "*.json").Select(file => Path.GetFileNameWithoutExtension(file))
                .Where(id => !id.Contains(TempMarker, StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList()
            : [];
    }

    private static string NewSetId(DateTimeOffset now, IReadOnlyCollection<string> existing)
    {
        string id = now.UtcDateTime.ToString(SetIdFormat, CultureInfo.InvariantCulture);
        string candidate = id;
        for (int n = 2; existing.Contains(candidate, StringComparer.Ordinal); n++)
            candidate = id + "-" + n.ToString(CultureInfo.InvariantCulture);
        return candidate;
    }

    private static DateTimeOffset? ParseSetTime(string id) =>
        DateTime.TryParseExact(id.Length >= SetIdFormat.Length ? id[..SetIdFormat.Length] : id, SetIdFormat, CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime time)
            ? new DateTimeOffset(time, TimeSpan.Zero)
            : null;

    private static string SetPath(string root, string id) => Path.Combine(root, SetsFolder, id + ".json");

    private static string StorePath(string root, string sha256) => Path.Combine(root, StoreFolder, sha256[..2], sha256);

    private static string JournalCopyPath(string root, string copy)
    {
        if (copy.Contains('/') || copy.Contains('\\') || copy.Contains(".."))
            throw new InvalidDataException("Invalid journal copy name in the backup: " + copy);
        return Path.Combine(root, JournalFolder, copy);
    }

    /// <summary>The destination of <paramref name="relative"/>; refuses names that would leave the folder.</summary>
    private static string DestinationPath(string destination, string relative)
    {
        string full = Path.GetFullPath(Path.Combine(destination, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!IsSameOrInside(full, destination) || string.Equals(full, destination, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid file name in the backup: " + relative);
        return full;
    }

    private static async Task<BackupSetDocument> ReadSetAsync(string root, string id, CancellationToken cancellationToken)
    {
        await using FileStream stream = OpenRead(SetPath(root, id));
        BackupSetDocument set = await JsonSerializer.DeserializeAsync<BackupSetDocument>(stream, JsonOptions.Pretty, cancellationToken)
            ?? throw new InvalidDataException("Unreadable backup: " + id);
        if (set.Format > SetFormat)
            throw new InvalidDataException($"Backup {id} was written by a newer version of TheVault.");
        if (set.Files.Any(file => file.Sha256.Length != 64 || !file.Sha256.All(Uri.IsHexDigit)))
            throw new InvalidDataException("Unreadable backup: " + id);
        return set;
    }

    private static Task WriteSetAsync(string root, BackupSetDocument set, CancellationToken cancellationToken) =>
        AtomicFile.WriteAllTextAsync(SetPath(root, set.Id), JsonSerializer.Serialize(set, JsonOptions.Pretty), new UTF8Encoding(false), cancellationToken);

    private static VaultBackupSet ToSummary(BackupSetDocument set) =>
        new(set.Id, set.VaultId, DateTimeOffset.Parse(set.CreatedUtc, CultureInfo.InvariantCulture), set.Machine,
            set.Files.Count + set.Journals.Count, set.Files.Sum(file => file.Size) + set.Journals.Sum(journal => journal.Length), set.AddedBytes,
            set.Generation);

    private static async Task<VaultMetadata> ReadMetadataAsync(string vaultPath, CancellationToken cancellationToken)
    {
        string metadataPath = Path.Combine(vaultPath, "vault.json");
        if (!File.Exists(metadataPath))
            throw new FileNotFoundException("No vault found at " + vaultPath, metadataPath);
        if (IsLink(metadataPath))
            throw new InvalidDataException("vault.json is a link.");
        await using FileStream stream = OpenRead(metadataPath);
        VaultMetadata metadata = await JsonSerializer.DeserializeAsync<VaultMetadata>(stream, JsonOptions.Pretty, cancellationToken)
            ?? throw new InvalidDataException("vault.json is unreadable.");
        if (string.IsNullOrWhiteSpace(metadata.VaultId) || !metadata.VaultId.All(char.IsAsciiLetterOrDigit))
            throw new InvalidDataException("vault.json names no valid vault id.");
        if (metadata.Format != "TheVault" || !VaultService.IsValidIndexFileName(metadata.IndexFile))
            throw new InvalidDataException("vault.json does not identify a valid vault index.");
        return metadata;
    }

    /// <summary>One backup at a time per backup folder (the GUI on close and a CLI run, say).</summary>
    private static async Task<FileStream> LockFolderAsync(string root, CancellationToken cancellationToken)
    {
        string path = Path.Combine(root, ".lock");
        while (true)
        {
            try
            {
                // As for the vault lock: on Unix the lock file stays, so every process locks the same inode.
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1,
                    OperatingSystem.IsWindows() ? FileOptions.DeleteOnClose : FileOptions.None);
            }
            catch (IOException)
            {
                await Task.Delay(LockRetryDelay, cancellationToken);
            }
        }
    }

    private static void DeleteTempFiles(string root)
    {
        foreach (string folder in new[] { StoreFolder, SetsFolder })
        {
            string path = Path.Combine(root, folder);
            if (!Directory.Exists(path))
                continue;
            foreach (string file in Directory.EnumerateFiles(path, "*" + TempMarker + "*", SearchOption.AllDirectories).ToList())
                TryDelete(file);
        }
    }

    private static FileStream OpenRead(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.Asynchronous | FileOptions.SequentialScan);

    private static FileStream OpenBackupRead(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.Asynchronous | FileOptions.SequentialScan);

    private static bool IsSameOrInside(string path, string folder)
    {
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        string parent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        return string.Equals(full, parent, StringComparison.OrdinalIgnoreCase)
            || full.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static void TryClear(string destination, bool created)
    {
        try
        {
            if (created)
            {
                Directory.Delete(destination, recursive: true);
                return;
            }
            foreach (string entry in Directory.EnumerateFileSystemEntries(destination).ToList())
            {
                if (Directory.Exists(entry))
                    Directory.Delete(entry, recursive: true);
                else
                    File.Delete(entry);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    // --- Set document ----------------------------------------------------------------------------

    internal sealed class BackupSetDocument
    {
        public int Format { get; set; } = SetFormat;
        public string Id { get; set; } = string.Empty;
        public string VaultId { get; set; } = string.Empty;
        public string CreatedUtc { get; set; } = string.Empty;
        public string Machine { get; set; } = string.Empty;
        public long? Generation { get; set; }
        public long AddedBytes { get; set; }
        public List<BackupFileEntry> Files { get; set; } = [];
        public List<BackupJournalEntry> Journals { get; set; } = [];
    }

    internal sealed class BackupFileEntry
    {
        public string Path { get; set; } = string.Empty;
        public string Sha256 { get; set; } = string.Empty;
        public long Size { get; set; }
        public long ModifiedTicks { get; set; }
    }

    /// <summary>A journal file of the vault: the first <see cref="Length"/> bytes of the copy
    /// <see cref="Copy"/>, with the SHA-256 of exactly those bytes.</summary>
    internal sealed class BackupJournalEntry
    {
        public string Path { get; set; } = string.Empty;
        public string Copy { get; set; } = string.Empty;
        public long Length { get; set; }
        public string Sha256 { get; set; } = string.Empty;
    }
}
