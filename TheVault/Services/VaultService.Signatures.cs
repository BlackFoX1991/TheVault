using System.Collections.Concurrent;
using System.Globalization;

namespace TheVault.Services;

/// <summary>
/// Signed rights and contents. Everyone in a vault knows the vault password, so the state itself (folder
/// grants, key slots, which object a file points to) can be written by any member. Signatures by the
/// members' own keys tell which of it is genuine:
/// <list type="bullet">
/// <item>A grant is valid when its granter signed it and was entitled to give it: the owner always; an
/// admin of the node through valid grants above it or other valid grants on it (no grant justifies
/// itself). The creator of a node (who signs a creator grant to themselves where they may create) gains only
/// the delete right by it: everything else they hold there comes from the folders above. A creator claim
/// cannot be told from a member who rewrites an existing node as their own, so it must not be worth more
/// than what a member can do to the state anyway. Inherited key slots are not signed: their rights come
/// from the valid folder grants.</item>
/// <item>Content is valid when its writer signed the content statement (with the SHA-256 of the object
/// file) and may write the file today, or when an admin or the owner confirmed it. Reading checks the
/// object against the fingerprint, since every reader knows the file key and could encrypt other content
/// under it.</item>
/// </list>
/// New grants and contents are always signed. The checks are enforced once the vault has
/// <see cref="VaultMetadata.PermissionsSigned"/> (new vaults, or after <c>sign-permissions</c>).
/// </summary>
public sealed partial class VaultService
{
    private const string GrantPrefix = "TheVault.Grant:v1";
    private const string ContentPrefix = "TheVault.Content:v1";
    private const string EndorsePrefix = "TheVault.Endorse:v1";

    // --- Statements ---------------------------------------------------------------------------

    internal static string GrantStatement(string vaultId, string nodeId, string user, IEnumerable<string> rights, bool creator, string by, string utc) =>
        string.Join('|', GrantPrefix, vaultId, nodeId, user.ToLowerInvariant(),
            string.Join(',', NormalizeRights(rights).Order(StringComparer.Ordinal)), creator ? "creator" : string.Empty, by.ToLowerInvariant(), utc);

    internal static string ContentStatement(string vaultId, string nodeId, long size, string? writtenUtc, string? writer, string sha256) =>
        string.Join('|', ContentPrefix, vaultId, nodeId, size.ToString(CultureInfo.InvariantCulture), writtenUtc ?? string.Empty,
            (writer ?? string.Empty).ToLowerInvariant(), sha256.ToLowerInvariant());

    internal static string ContentStatement(VaultContext ctx, VfsNode file) =>
        ContentStatement(ctx.Metadata.VaultId, file.Id, file.Size, file.WrittenUtc, file.ModifiedBy, file.ObjectSha256 ?? string.Empty);

    internal static string EndorseStatement(string by, string utc, string contentStatement) =>
        string.Join('|', EndorsePrefix, by.ToLowerInvariant(), utc, contentStatement);

    /// <summary>The id of a node created by <paramref name="creator"/> with <paramref name="nonce"/>.</summary>
    internal static string CreatedNodeId(string vaultId, string creator, string nonce) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("TheVault.Node:v1|" + vaultId + "|" + creator.ToLowerInvariant() + "|" + nonce)))[..32];

    // --- Signing ------------------------------------------------------------------------------

    /// <summary>Makes the acting user the creator of a new <paramref name="node"/>: its id follows from them.</summary>
    private static void AssignCreatedNodeId(VaultContext ctx, VfsNode node)
    {
        node.CreatedBy = ctx.ActorId;
        node.CreatorNonce = Convert.ToHexStringLower(CryptoService.RandomBytes(16));
        node.Id = CreatedNodeId(ctx.Metadata.VaultId, ctx.ActorId, node.CreatorNonce);
    }

    private static GrantSignature SignGrant(VaultContext ctx, VfsNode node, string user, IEnumerable<string> rights, bool creator = false)
    {
        string utc = UtcNow.ToString("O");
        return new GrantSignature
        {
            By = ctx.ActorId,
            Utc = utc,
            Creator = creator,
            Signature = ctx.Identity.Sign(GrantStatement(ctx.Metadata.VaultId, node.Id, user, rights, creator, ctx.ActorId, utc))
        };
    }

    /// <summary>Signs a folder grant in place (the rights are those in <see cref="VfsNode.Acl"/>).</summary>
    private static void SignFolderGrant(VaultContext ctx, VfsNode folder, string user, bool creator = false)
    {
        folder.AclGrants ??= new Dictionary<string, GrantSignature>(StringComparer.OrdinalIgnoreCase);
        folder.AclGrants[user] = SignGrant(ctx, folder, user, folder.Acl[user], creator);
        ctx.GrantsChanged();
    }

    /// <summary>Records the acting user as the writer of a file's new content and signs the statement.</summary>
    private static void SignContent(VaultContext ctx, VfsNode file, string objectSha256)
    {
        file.ObjectSha256 = objectSha256;
        file.ModifiedBy = ctx.ActorId;
        file.ContentEndorsements = null;
        file.ContentSignature = ctx.Identity.Sign(ContentStatement(ctx, file));
    }

    /// <summary>The acting user confirms the current content of <paramref name="file"/>.</summary>
    private static void EndorseContent(VaultContext ctx, VfsNode file)
    {
        string utc = UtcNow.ToString("O");
        string signature = ctx.Identity.Sign(EndorseStatement(ctx.ActorId, utc, ContentStatement(ctx, file)));
        file.ContentEndorsements ??= [];
        file.ContentEndorsements.RemoveAll(endorsement => endorsement.By.Equals(ctx.ActorId, StringComparison.OrdinalIgnoreCase));
        file.ContentEndorsements.Add(new ContentEndorsement { By = ctx.ActorId, Utc = utc, Signature = signature });
    }

    // --- Verifying ----------------------------------------------------------------------------

    // Verified signatures of this process, by hash of signer, statement and signature. A result depends on
    // nothing else (the signer id is the hash of their public key), so it can be kept across operations.
    private static readonly ConcurrentDictionary<string, bool> SignatureResults = new(StringComparer.Ordinal);
    private const int SignatureResultLimit = 200_000;
    private static long _signatureChecks;

    /// <summary>How many signatures were actually checked (not taken from the cache) in this process (tests).</summary>
    internal static long SignatureChecks => Interlocked.Read(ref _signatureChecks);

    private static bool VerifySignature(VaultContext ctx, string signer, string statement, string? signature)
    {
        if (string.IsNullOrEmpty(signature) || string.IsNullOrEmpty(signer))
            return false;
        string key = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(signer.ToLowerInvariant() + "\n" + statement + "\n" + signature)));
        if (SignatureResults.TryGetValue(key, out bool known))
            return known;

        // An unknown signer is not remembered: they may become known (a grant adds them to the users).
        if (SignerKey(ctx, signer) is not { } identity)
            return false;

        bool valid;
        Interlocked.Increment(ref _signatureChecks);
        try { valid = identity.Verify(statement, signature); }
        catch (Exception ex) when (ex is CryptographicException or FormatException) { valid = false; }

        if (SignatureResults.Count >= SignatureResultLimit)
            SignatureResults.Clear();
        SignatureResults[key] = valid;
        return valid;
    }

    /// <summary>The public key of <paramref name="userId"/>, checked against the id (the hash of the key);
    /// <c>null</c> for an unknown user or a key that does not match.</summary>
    private static VaultIdentity? SignerKey(VaultContext ctx, string userId)
    {
        if (ctx.SignerKeys.TryGetValue(userId, out VaultIdentity? cached))
            return cached;
        VaultIdentity? identity = null;
        string? pem = IsOwner(ctx, userId) ? ctx.Metadata.OwnerPublicPem
            : ctx.Index.Users.TryGetValue(userId, out UserEntry? user) ? user.PublicPem : null;
        if (!string.IsNullOrWhiteSpace(pem)
            && string.Equals(CryptoService.Sha256Hex(pem), userId, StringComparison.OrdinalIgnoreCase))
        {
            try { identity = VaultIdentity.ImportPublicKey(pem); }
            catch (Exception ex) when (ex is CryptographicException or ArgumentException or InvalidDataException) { identity = null; }
        }
        // Unknown users are looked up again next time: a grant in this operation may add them.
        if (identity is not null)
            ctx.SignerKeys[userId] = identity;
        return identity;
    }

    // --- Valid rights -------------------------------------------------------------------------

    private readonly record struct GrantEntry(string User, List<string> Rights, GrantSignature? Grant);

    /// <summary>
    /// The valid rights per user at folder <paramref name="dirPath"/>: the valid grants on it and on every
    /// folder above it. A missing node inherits the rights of its parent.
    /// </summary>
    private static Dictionary<string, HashSet<string>> ValidRightsAt(VaultContext ctx, string dirPath)
    {
        (long, int) stamp = (ctx.Index.Nodes.Version, ctx.GrantChanges);
        if (ctx.FolderRightsStamp != stamp)
        {
            ctx.FolderRights.Clear();
            ctx.FolderRightsStamp = stamp;
        }
        if (ctx.FolderRights.TryGetValue(dirPath, out Dictionary<string, HashSet<string>>? cached))
            return cached;

        Dictionary<string, HashSet<string>> above = dirPath == "/" ? new(StringComparer.OrdinalIgnoreCase) : ValidRightsAt(ctx, VfsPath.ParentOf(dirPath));
        Dictionary<string, HashSet<string>> result = above;
        if (ctx.Index.Nodes.TryGetValue(dirPath, out VfsNode? node) && node.Type == "dir" && node.Acl.Count > 0)
        {
            List<GrantEntry> entries = node.Acl.Select(pair => new GrantEntry(pair.Key, pair.Value, node.AclGrants?.GetValueOrDefault(pair.Key))).ToList();
            Dictionary<string, List<string>> level = ValidGrants(ctx, node, above, entries);
            if (level.Count > 0)
            {
                result = above.ToDictionary(pair => pair.Key, pair => new HashSet<string>(pair.Value, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
                foreach ((string user, List<string> rights) in level)
                    AddRights(result, user, rights);
            }
        }
        ctx.FolderRights[dirPath] = result;
        return result;
    }

    /// <summary>The users whose grant on <paramref name="node"/> itself is valid: folder grants on a folder,
    /// direct grants on a file.</summary>
    private static HashSet<string> ValidGrantUsers(VaultContext ctx, VfsNode node) =>
        EffectiveGrants(ctx, node).Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The valid grants on <paramref name="node"/> itself with the rights they are worth (a creator
    /// grant only its delete right): folder grants on a folder, direct grants on a file.</summary>
    private static Dictionary<string, List<string>> EffectiveGrants(VaultContext ctx, VfsNode node)
    {
        if (node.Type == "file")
            return ValidDirectGrants(ctx, node);
        if (node.Acl.Count == 0)
            return new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, HashSet<string>> above = node.Path == "/"
            ? new(StringComparer.OrdinalIgnoreCase)
            : ValidRightsAt(ctx, VfsPath.ParentOf(node.Path));
        List<GrantEntry> entries = node.Acl.Select(pair => new GrantEntry(pair.Key, pair.Value, node.AclGrants?.GetValueOrDefault(pair.Key))).ToList();
        return ValidGrants(ctx, node, above, entries);
    }

    private static GrantSignature? GrantOf(VfsNode node, string user) =>
        node.Type == "dir" ? node.AclGrants?.GetValueOrDefault(user) : node.KeySlots.GetValueOrDefault(user)?.Grant;

    /// <summary>The valid direct grants on <paramref name="file"/> (its signed key slots), by user.</summary>
    private static Dictionary<string, List<string>> ValidDirectGrants(VaultContext ctx, VfsNode file)
    {
        Dictionary<string, HashSet<string>> above = ValidRightsAt(ctx, VfsPath.ParentOf(file.Path));
        List<GrantEntry> entries = file.KeySlots.Where(pair => pair.Value.Origin != KeySlotOrigin.Inherited)
            .Select(pair => new GrantEntry(pair.Key, pair.Value.Rights, pair.Value.Grant)).ToList();
        return entries.Count == 0 ? new(StringComparer.OrdinalIgnoreCase) : ValidGrants(ctx, file, above, entries);
    }

    /// <summary>The valid rights of <paramref name="user"/> on <paramref name="file"/>: from the folders
    /// above it and from its own valid direct grant.</summary>
    private static HashSet<string> ValidFileRights(VaultContext ctx, VfsNode file, string user)
    {
        var rights = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (ValidRightsAt(ctx, VfsPath.ParentOf(file.Path)).TryGetValue(user, out HashSet<string>? inherited))
            rights.UnionWith(inherited);
        if (ValidDirectGrants(ctx, file).TryGetValue(user, out List<string>? direct))
            rights.UnionWith(direct.Select(right => right.Trim().ToLowerInvariant()));
        return rights;
    }

    /// <summary>Whether <paramref name="user"/> holds <paramref name="right"/> on <paramref name="path"/> by valid grants.</summary>
    private static bool HasValidRight(VaultContext ctx, string path, string user, string right)
    {
        if (IsOwner(ctx, user))
            return true;
        if (ctx.Index.Nodes.TryGetValue(path, out VfsNode? node) && node.Type == "file")
            return ContainsRight(ValidFileRights(ctx, node, user), right);
        return ValidRightsAt(ctx, path).TryGetValue(user, out HashSet<string>? rights) && ContainsRight(rights, right);
    }

    /// <summary>
    /// The grants among <paramref name="entries"/> on <paramref name="node"/> that are valid, given the valid
    /// rights <paramref name="above"/> the node. Grants on the same node can justify each other (an admin made
    /// valid by one grant may sign others), so this runs until nothing changes; a grant never justifies itself.
    /// </summary>
    private static Dictionary<string, List<string>> ValidGrants(VaultContext ctx, VfsNode node,
        IReadOnlyDictionary<string, HashSet<string>> above, List<GrantEntry> entries)
    {
        var valid = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (GrantEntry entry in entries)
            {
                if (valid.ContainsKey(entry.User))
                    continue;
                GrantBasis basis = GrantBasisOf(ctx, node, entry, above, valid);
                if (basis == GrantBasis.None)
                    continue;
                valid[entry.User] = basis == GrantBasis.Creator ? CreatorRights(entry.Rights) : entry.Rights;
                changed = true;
            }
        }
        return valid;
    }

    /// <summary>Why a grant holds: not at all, fully (owner, admin), or only as a creator grant.</summary>
    private enum GrantBasis { None, Full, Creator }

    private static GrantBasis GrantBasisOf(VaultContext ctx, VfsNode node, GrantEntry entry,
        IReadOnlyDictionary<string, HashSet<string>> above, Dictionary<string, List<string>> validHere)
    {
        if (IsOwner(ctx, entry.User))
            return GrantBasis.Full; // the owner holds every right anyway
        if (entry.Grant is not { } grant || string.IsNullOrEmpty(grant.Signature) || string.IsNullOrEmpty(grant.By))
            return GrantBasis.None;

        GrantBasis basis;
        if (IsOwner(ctx, grant.By)
            || (!grant.Creator && (HoldsRight(above, grant.By, "admin")
                || (!grant.By.Equals(entry.User, StringComparison.OrdinalIgnoreCase)
                    && validHere.TryGetValue(grant.By, out List<string>? granterRights) && ContainsRight(granterRights, "admin")))))
            basis = GrantBasis.Full;
        else if (grant.Creator && IsCreatorGrant(ctx, node, entry.User, grant, above))
            basis = GrantBasis.Creator;
        else
            return GrantBasis.None;

        return VerifySignature(ctx, grant.By,
            GrantStatement(ctx.Metadata.VaultId, node.Id, entry.User, entry.Rights, grant.Creator, grant.By, grant.Utc), grant.Signature)
            ? basis
            : GrantBasis.None;
    }

    /// <summary>What a creator grant is worth: the delete right on what they created, nothing more (see the
    /// class remarks).</summary>
    private static List<string> CreatorRights(List<string> granted) =>
        ContainsRight(granted, "delete") ? ["delete"] : [];

    /// <summary>A creator grant: given by the user to themselves, on a node whose id follows from them as its
    /// creator, in a folder where they may create.</summary>
    private static bool IsCreatorGrant(VaultContext ctx, VfsNode node, string user, GrantSignature grant, IReadOnlyDictionary<string, HashSet<string>> above) =>
        grant.By.Equals(user, StringComparison.OrdinalIgnoreCase)
        && user.Equals(node.CreatedBy, StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrEmpty(node.CreatorNonce)
        && string.Equals(node.Id, CreatedNodeId(ctx.Metadata.VaultId, user, node.CreatorNonce), StringComparison.Ordinal)
        && HoldsRight(above, user, "create");

    private static bool HoldsRight(IReadOnlyDictionary<string, HashSet<string>> rights, string user, string right) =>
        rights.TryGetValue(user, out HashSet<string>? held) && ContainsRight(held, right);

    private static void AddRights(Dictionary<string, HashSet<string>> rights, string user, IEnumerable<string> add)
    {
        if (!rights.TryGetValue(user, out HashSet<string>? held))
            rights[user] = held = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string right in add)
        {
            string normalized = right.Trim().ToLowerInvariant();
            if (normalized.Length > 0)
                held.Add(normalized);
        }
    }

    // --- Content ------------------------------------------------------------------------------

    /// <summary>What a content statement is about and who vouches for it: the current content of a file or an
    /// earlier version.</summary>
    private readonly record struct ContentClaim(string NodeId, long Size, string? WrittenUtc, string? Writer, string? Sha256,
        string? Signature, List<ContentEndorsement>? Endorsements)
    {
        public string Statement(string vaultId) => ContentStatement(vaultId, NodeId, Size, WrittenUtc, Writer, Sha256 ?? string.Empty);
    }

    private static ContentClaim ClaimOf(VfsNode file) =>
        new(file.Id, file.Size, file.WrittenUtc, file.ModifiedBy, file.ObjectSha256, file.ContentSignature, file.ContentEndorsements);

    private static ContentClaim ClaimOf(string nodeId, FileVersion version) =>
        new(nodeId, version.Size, version.WrittenUtc, version.ModifiedBy, version.ObjectSha256, version.ContentSignature, version.ContentEndorsements);

    /// <summary>
    /// What the signatures say about <paramref name="claim"/>, judged with the rights at <paramref name="path"/>
    /// (the writer must be allowed to write the file, a confirming user to administer it). Without a path
    /// (items in the trash, which have no place) only the signatures themselves are checked.
    /// </summary>
    private static VaultContentStatus StatusOf(VaultContext ctx, string? path, ContentClaim claim)
    {
        if (string.IsNullOrEmpty(claim.Sha256))
            return VaultContentStatus.Unsigned;
        string statement = claim.Statement(ctx.Metadata.VaultId);
        if (claim.Writer is { } writer && VerifySignature(ctx, writer, statement, claim.Signature)
            && (path is null || HasValidRight(ctx, path, writer, "write")))
            return VaultContentStatus.Valid;
        foreach (ContentEndorsement endorsement in claim.Endorsements ?? [])
        {
            if (VerifySignature(ctx, endorsement.By, EndorseStatement(endorsement.By, endorsement.Utc, statement), endorsement.Signature)
                && (path is null || HasValidRight(ctx, path, endorsement.By, "admin")))
                return VaultContentStatus.Endorsed;
        }
        return claim.Signature is null && claim.Endorsements is not { Count: > 0 }
            ? VaultContentStatus.Unsigned
            : VaultContentStatus.Invalid;
    }

    /// <summary>What the signatures say about the current content of <paramref name="file"/>.</summary>
    internal static VaultContentStatus GetContentStatus(VaultContext ctx, VfsNode file) =>
        file.Type != "file" ? VaultContentStatus.Unsigned : StatusOf(ctx, file.Path, ClaimOf(file));

    /// <summary>
    /// What the signatures say about an earlier version of <paramref name="file"/>: the same rule as for
    /// the current content (its writer may write the file, or an admin confirmed it). Rights a writer had
    /// back then cannot be told apart from forged ones, so when the writer loses them, their versions are confirmed
    /// by the admin who changes the rights.
    /// </summary>
    internal static VaultContentStatus GetVersionStatus(VaultContext ctx, VfsNode file, FileVersion version) =>
        StatusOf(ctx, file.Path, ClaimOf(file.Id, version));

    private static bool IsTrusted(VaultContentStatus status) => status is VaultContentStatus.Valid or VaultContentStatus.Endorsed;

    /// <summary>Refuses to hand out the current content of <paramref name="file"/> when the vault enforces
    /// signatures and the content is not covered by one, unless <paramref name="allowUnverified"/>.</summary>
    private static void EnsureTrustedContent(VaultContext ctx, VfsNode file, bool allowUnverified)
    {
        if (!ctx.Metadata.PermissionsSigned || allowUnverified)
            return;
        VaultContentStatus status = GetContentStatus(ctx, file);
        if (!IsTrusted(status))
            throw new VaultUnverifiedContentException(file.Path, status);
    }

    /// <summary>Like <see cref="EnsureTrustedContent"/> for an earlier version.</summary>
    private static void EnsureTrustedVersion(VaultContext ctx, VfsNode file, FileVersion version, bool allowUnverified)
    {
        if (!ctx.Metadata.PermissionsSigned || allowUnverified)
            return;
        VaultContentStatus status = GetVersionStatus(ctx, file, version);
        if (!IsTrusted(status))
            throw new VaultUnverifiedContentException(file.Path, status);
    }

    /// <summary>The acting user confirms an earlier version of the file <paramref name="nodeId"/>.</summary>
    private static void EndorseVersion(VaultContext ctx, string nodeId, FileVersion version)
    {
        string utc = UtcNow.ToString("O");
        string signature = ctx.Identity.Sign(EndorseStatement(ctx.ActorId, utc, ClaimOf(nodeId, version).Statement(ctx.Metadata.VaultId)));
        version.ContentEndorsements ??= [];
        version.ContentEndorsements.RemoveAll(endorsement => endorsement.By.Equals(ctx.ActorId, StringComparison.OrdinalIgnoreCase));
        version.ContentEndorsements.Add(new ContentEndorsement { By = ctx.ActorId, Utc = utc, Signature = signature });
    }

    /// <summary>
    /// The same content of <paramref name="file"/> was written into a new object (re-encrypted on a move or by
    /// upgrade-objects): the fingerprint changes, the writer stays. When the content was trusted before, the
    /// acting user signs it again if they are its writer and confirms it otherwise (when they may: admin). Content
    /// that was not trusted stays unsigned: re-encrypting must not make it valid.
    /// </summary>
    private static void ResignRewrittenContent(VaultContext ctx, VfsNode file, string objectSha256, bool wasTrusted, bool inTrash = false)
    {
        file.ObjectSha256 = objectSha256;
        file.ContentSignature = null;
        file.ContentEndorsements = null;
        if (!wasTrusted)
            return;
        if (string.Equals(file.ModifiedBy, ctx.ActorId, StringComparison.OrdinalIgnoreCase))
            file.ContentSignature = ctx.Identity.Sign(ContentStatement(ctx, file));
        else if (IsOwner(ctx, ctx.ActorId) || (!inTrash && HasValidRight(ctx, file.Path, ctx.ActorId, "admin")))
            EndorseContent(ctx, file);
        else
            VaultOutput.Warn($"The content of {file.Path} was re-encrypted, and you cannot confirm it (no admin right): ask an admin to confirm it.");
    }

    /// <summary>Like <see cref="ResignRewrittenContent"/> for an earlier version (owner only: upgrade-objects).</summary>
    private static void ResignRewrittenVersion(VaultContext ctx, string nodeId, FileVersion version, string objectSha256, bool wasTrusted)
    {
        version.ObjectSha256 = objectSha256;
        version.ContentSignature = null;
        version.ContentEndorsements = null;
        if (!wasTrusted)
            return;
        string statement = ClaimOf(nodeId, version).Statement(ctx.Metadata.VaultId);
        if (string.Equals(version.ModifiedBy, ctx.ActorId, StringComparison.OrdinalIgnoreCase))
        {
            version.ContentSignature = ctx.Identity.Sign(statement);
            return;
        }
        string utc = UtcNow.ToString("O");
        version.ContentEndorsements = [new ContentEndorsement { By = ctx.ActorId, Utc = utc, Signature = ctx.Identity.Sign(EndorseStatement(ctx.ActorId, utc, statement)) }];
    }

    // --- Keeping what was valid across a change of rights --------------------------------------

    /// <summary>The grants, contents and earlier versions that were valid before a change of rights.</summary>
    private sealed record TrustedState(List<(VfsNode Node, string User)> Grants, List<VfsNode> Contents, List<(VfsNode File, FileVersion Version)> Versions);

    /// <summary>
    /// Records which grants and contents at <paramref name="nodes"/> are valid now, before a change of rights
    /// (revoke, a narrower grant, move, restore from the trash). <c>null</c> when the vault does not enforce
    /// signatures.
    /// </summary>
    private static TrustedState? CaptureTrustedState(VaultContext ctx, IEnumerable<VfsNode> nodes)
    {
        if (!ctx.Metadata.PermissionsSigned)
            return null;
        var grants = new List<(VfsNode, string)>();
        var contents = new List<VfsNode>();
        var versions = new List<(VfsNode, FileVersion)>();
        foreach (VfsNode node in nodes)
        {
            foreach (string user in ValidGrantUsers(ctx, node))
            {
                // Creator grants are not signed again by someone else: that would make them full grants.
                if (!IsOwner(ctx, user) && GrantOf(node, user)?.Creator != true)
                    grants.Add((node, user));
            }
            if (node.Type != "file")
                continue;
            if (IsTrusted(GetContentStatus(ctx, node)))
                contents.Add(node);
            foreach (FileVersion version in ctx.Index.History.Get(node.Id)?.Versions ?? [])
            {
                if (IsTrusted(GetVersionStatus(ctx, node, version)))
                    versions.Add((node, version));
            }
        }
        return new TrustedState(grants, contents, versions);
    }

    /// <summary>
    /// After a change of rights, keeps what was valid before valid: a grant whose granter lost the right to
    /// give it, or content whose writer may no longer write it, is signed again (grants) or confirmed
    /// (content) by the acting user where they are admin. Otherwise the user is told. Grants and contents that
    /// the change itself took away (the revoked entry) are no longer there and stay away.
    /// </summary>
    private static void KeepTrustedState(VaultContext ctx, TrustedState? before)
    {
        if (before is null)
            return;
        int unconfirmed = 0;
        // Top down: a grant signed again on a folder can make the grants below it valid again.
        foreach ((VfsNode node, string user) in before.Grants.OrderBy(grant => PathDepth(grant.Node.Path)))
        {
            if (!ctx.Index.Nodes.TryGetValue(node.Path, out VfsNode? current) || !ReferenceEquals(current, node)
                || ValidGrantUsers(ctx, node).Contains(user))
                continue;
            if (node.Type == "dir" ? !node.Acl.ContainsKey(user)
                : !node.KeySlots.TryGetValue(user, out KeySlot? slot) || slot.Origin == KeySlotOrigin.Inherited)
                continue;
            if (!HasValidRight(ctx, node.Path, ctx.ActorId, "admin"))
            {
                unconfirmed++;
                continue;
            }
            if (node.Type == "dir")
            {
                SignFolderGrant(ctx, node, user);
            }
            else
            {
                KeySlot fileSlot = node.KeySlots[user];
                fileSlot.Grant = SignGrant(ctx, node, user, fileSlot.Rights);
                ctx.GrantsChanged();
            }
        }

        foreach (VfsNode file in before.Contents)
        {
            if (!ctx.Index.Nodes.TryGetValue(file.Path, out VfsNode? current) || !ReferenceEquals(current, file)
                || IsTrusted(GetContentStatus(ctx, file)))
                continue;
            if (HasValidRight(ctx, file.Path, ctx.ActorId, "admin"))
                EndorseContent(ctx, file);
            else
                unconfirmed++;
        }

        var changedHistories = new HashSet<string>(StringComparer.Ordinal);
        foreach ((VfsNode file, FileVersion version) in before.Versions)
        {
            if (!ctx.Index.Nodes.TryGetValue(file.Path, out VfsNode? current) || !ReferenceEquals(current, file)
                || IsTrusted(GetVersionStatus(ctx, file, version)))
                continue;
            if (HasValidRight(ctx, file.Path, ctx.ActorId, "admin"))
            {
                EndorseVersion(ctx, file.Id, version);
                changedHistories.Add(file.Id);
            }
            else
            {
                unconfirmed++;
            }
        }
        foreach (string nodeId in changedHistories)
        {
            if (ctx.Index.History.Get(nodeId) is { } history)
                ctx.Index.History.Set(history);
        }

        if (unconfirmed > 0)
            VaultOutput.Warn($"{unconfirmed} grant(s) or file content(s) lost the signature that backed them (their granter or writer lacks the right in the new place) and you are not admin there to sign them again. Ask an admin there to confirm them ('confirm --vpath') or to grant them again.");
    }

    // --- Rights for key distribution ----------------------------------------------------------

    /// <summary>
    /// Who inherits read or write on <paramref name="path"/> from the folders above it: by the valid folder
    /// grants when the vault enforces signatures (a forged grant gets no file key), else by all of them.
    /// </summary>
    private static Dictionary<string, List<string>> InheritedFileRights(VaultContext ctx, string path)
    {
        if (!ctx.Metadata.PermissionsSigned)
            return CollectInheritedDirectoryRights(ctx.Index, path);
        return ValidRightsAt(ctx, VfsPath.ParentOf(path))
            .Where(pair => RequiresFileKey(pair.Value))
            .ToDictionary(pair => pair.Key, pair => NormalizeRights(pair.Value), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Whether the key slot of <paramref name="userId"/> on <paramref name="file"/> rests on valid
    /// grants (always true while the vault does not enforce signatures).</summary>
    private static bool IsSlotBacked(VaultContext ctx, VfsNode file, string userId)
    {
        if (!ctx.Metadata.PermissionsSigned || IsOwner(ctx, userId))
            return true;
        return RequiresFileKey(ValidFileRights(ctx, file, userId));
    }

    // --- verify -------------------------------------------------------------------------------

    /// <summary>What verify found about the signatures (signed vaults only).</summary>
    private sealed class SignatureFindings
    {
        public int Grants { get; set; }
        public int Contents { get; set; }
        public int Versions { get; set; }
        public List<string> Paths { get; } = [];

        public void Note(VaultContext ctx, VfsNode node)
        {
            if (Paths.Count < 20 && HasRight(ctx, node.Path, node.Type == "file" ? "read" : "list") && !Paths.Contains(node.Path))
                Paths.Add(node.Path);
        }

        public void AddVersion(VaultContext ctx, VfsNode file)
        {
            Versions++;
            Note(ctx, file);
        }
    }

    /// <summary>Counts the grants on <paramref name="node"/> and its content that no valid signature backs.</summary>
    private static void CheckSignatures(VaultContext ctx, VfsNode node, SignatureFindings findings)
    {
        if (!ctx.Metadata.PermissionsSigned)
            return;
        HashSet<string> valid = ValidGrantUsers(ctx, node);
        IEnumerable<string> granted = node.Type == "dir"
            ? node.Acl.Keys
            : node.KeySlots.Where(pair => pair.Value.Origin != KeySlotOrigin.Inherited).Select(pair => pair.Key);
        int rejected = granted.Count(user => !IsOwner(ctx, user) && !valid.Contains(user));
        if (node.Type == "file")
            rejected += node.KeySlots.Count(pair => pair.Value.Origin == KeySlotOrigin.Inherited && !IsSlotBacked(ctx, node, pair.Key));
        if (rejected > 0)
        {
            findings.Grants += rejected;
            findings.Note(ctx, node);
        }
        if (node.Type == "file" && !IsTrusted(GetContentStatus(ctx, node)))
        {
            findings.Contents++;
            findings.Note(ctx, node);
        }
    }

    private static void ReportSignatureFindings(VaultContext ctx, SignatureFindings findings)
    {
        if (!ctx.Metadata.PermissionsSigned)
        {
            VaultOutput.Write("Signed rights: not enforced. The owner can turn them on with 'sign-permissions'.");
            return;
        }
        if (findings.Grants + findings.Contents + findings.Versions == 0)
        {
            VaultOutput.Write("Signatures OK: every grant and every file content is backed by a valid signature.");
            return;
        }
        VaultOutput.Warn($"Signatures: {findings.Grants} grant(s) are not backed by a valid signature and are ignored; " +
            $"{findings.Contents} file content(s) and {findings.Versions} earlier version(s) are not covered by one and are not handed out." +
            (findings.Paths.Count > 0 ? " Affected: " + string.Join(", ", findings.Paths) : string.Empty));
    }

    /// <summary>Compares an object file with the fingerprint its content statement names (no key needed).</summary>
    private static async Task EnsureFingerprintAsync(VaultContext ctx, string objectPath, string? expectedSha256, string what, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(expectedSha256))
            return;
        string actual = await VaultObjectStorageService.ComputeFingerprintAsync(objectPath, cancellationToken);
        if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"The object of {what} does not match the fingerprint its content signature names: it was replaced or damaged.");
    }

    // --- Commands -----------------------------------------------------------------------------

    /// <summary>CLI <c>sign-permissions</c> (owner).</summary>
    public void SignPermissions(CommandLine cli)
    {
        VaultSignatureResult result = SignPermissionsAsync(cli).GetAwaiter().GetResult();
        VaultOutput.Write($"Signed rights are now enforced: {result.Grants} grant(s) signed, {result.Contents} file content(s) and {result.Versions} earlier version(s) confirmed.");
        if (result.Mismatches > 0)
            VaultOutput.Warn($"{result.Mismatches} object(s) do not match the fingerprint recorded for them and were not confirmed: they are not handed out until an admin confirms them.");
    }

    /// <summary>
    /// Owner only, once: turns on signed rights and contents for a vault from before them. The owner signs
    /// every grant there is and confirms every content and version as it is now (fingerprinting objects
    /// that have none yet), then the vault enforces the signatures and the anchor next to each member's key
    /// pins that. Run it when the vault is known to be in order: whatever is in it now is vouched for.
    /// </summary>
    public async Task<VaultSignatureResult> SignPermissionsAsync(CommandLine cli, VaultExecutionOptions? options = null)
    {
        CancellationToken cancellationToken = GetCancellationToken(options);
        await using IAsyncDisposable access = await AcquireWriteAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        if (!IsOwner(ctx, ctx.ActorId))
            throw new UnauthorizedAccessException("Only the vault owner can turn on signed rights.");
        if (ctx.Metadata.PermissionsSigned)
            throw new InvalidOperationException("This vault already enforces signed rights and contents.");

        List<VfsNode> nodes = EnumerateAll(ctx.Index).ToList();
        List<VfsNode> files = nodes.Where(node => node.Type == "file").ToList();
        ResolveLegacySlotOrigins(ctx, files);
        var counts = new SigningCounts();
        foreach (VfsNode node in nodes)
            counts.Grants += SignAllGrants(ctx, node);

        // The grants are signed first, so content whose writer may write it is valid by their own signature.
        foreach (VfsNode file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await ConfirmFileAsync(ctx, file, file.Path, counts, cancellationToken);
        }

        foreach (string id in ctx.Index.TrashItems.Keys.ToList())
        {
            TrashItem item = ctx.Index.TrashItems.Get(id)!;
            foreach (VfsNode node in item.Nodes)
            {
                counts.Grants += SignAllGrants(ctx, node);
                if (node.Type == "file")
                    await ConfirmContentAsync(ctx, node, null, counts, cancellationToken);
            }
            foreach (FileHistory history in item.Histories)
                await ConfirmVersionsAsync(ctx, history, null, counts, cancellationToken);
            ctx.Index.TrashItems.Set(item);
        }

        ctx.Metadata.PermissionsSigned = true;
        AddJournal(ctx, "sign-permissions", "/", new { type = "sign-permissions", grants = counts.Grants, contents = counts.Contents, versions = counts.Versions });
        await SaveIndexAsync(ctx, CancellationToken.None);
        return counts.Result;
    }

    /// <summary>CLI <c>confirm --vpath</c> (admin).</summary>
    public void Confirm(CommandLine cli)
    {
        VaultSignatureResult result = ConfirmAsync(cli).GetAwaiter().GetResult();
        VaultOutput.Write(result.Contents + result.Versions == 0
            ? "Nothing to confirm: every content there is covered by a valid signature."
            : $"Confirmed {result.Contents} file content(s) and {result.Versions} earlier version(s).");
        if (result.Mismatches > 0)
            VaultOutput.Warn($"{result.Mismatches} object(s) do not match the fingerprint recorded for them and were not confirmed (replaced or damaged).");
    }

    /// <summary>
    /// The acting user confirms the content of the file <c>--vpath</c>, or of every file below the folder
    /// <c>--vpath</c>, that no valid signature covers (its writer lost the write right, or it predates
    /// signatures), with its earlier versions. Only files they administer; the owner everywhere. An object that
    /// no longer matches the fingerprint its writer signed is not confirmed: it was replaced.
    /// </summary>
    public async Task<VaultSignatureResult> ConfirmAsync(CommandLine cli, VaultExecutionOptions? options = null)
    {
        CancellationToken cancellationToken = GetCancellationToken(options);
        await using IAsyncDisposable access = await AcquireWriteAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        string path = VfsPath.Normalize(cli.Need("vpath"));
        GetExistingNode(ctx.Index, path);
        EnsureRight(ctx, path, "admin");
        var counts = new SigningCounts();
        foreach (VfsNode file in EnumerateSubtree(ctx.Index, path).Where(node => node.Type == "file").ToList())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (HasValidRight(ctx, file.Path, ctx.ActorId, "admin"))
                await ConfirmFileAsync(ctx, file, file.Path, counts, cancellationToken);
        }

        if (counts.Contents + counts.Versions > 0)
        {
            AddJournal(ctx, "confirm", path, new { type = "confirm", path, contents = counts.Contents, versions = counts.Versions });
            await SaveIndexAsync(ctx, CancellationToken.None);
        }
        return counts.Result;
    }

    private sealed class SigningCounts
    {
        public int Grants;
        public int Contents;
        public int Versions;
        public int Mismatches;

        public VaultSignatureResult Result => new(Grants, Contents, Versions, Mismatches);
    }

    /// <summary>The acting user (the owner) signs every grant on <paramref name="node"/>: folder grants, or
    /// a file's direct grants. Returns how many.</summary>
    private static int SignAllGrants(VaultContext ctx, VfsNode node)
    {
        int signed = 0;
        if (node.Type == "dir")
        {
            foreach (string user in node.Acl.Keys.ToList())
            {
                if (IsOwner(ctx, user))
                    continue;
                SignFolderGrant(ctx, node, user);
                signed++;
            }
            return signed;
        }

        foreach ((string user, KeySlot slot) in node.KeySlots)
        {
            if (IsOwner(ctx, user) || slot.Origin == KeySlotOrigin.Inherited)
                continue;
            slot.Grant = SignGrant(ctx, node, user, slot.Rights);
            signed++;
        }
        if (signed > 0)
            ctx.GrantsChanged();
        return signed;
    }

    /// <summary>Confirms the current content of a file in place and its earlier versions where needed.</summary>
    private static async Task ConfirmFileAsync(VaultContext ctx, VfsNode file, string path, SigningCounts counts, CancellationToken cancellationToken)
    {
        await ConfirmContentAsync(ctx, file, path, counts, cancellationToken);
        if (ctx.Index.History.Get(file.Id) is { } history && await ConfirmVersionsAsync(ctx, history, file, counts, cancellationToken))
            ctx.Index.History.Set(history);
    }

    /// <summary>
    /// Confirms <paramref name="file"/>'s current content unless a valid signature already covers it, judged
    /// at <paramref name="path"/> (<c>null</c>: an item in the trash, by its signatures). The object gets a
    /// fingerprint if it has none; one that does not match its fingerprint is not confirmed.
    /// </summary>
    private static async Task ConfirmContentAsync(VaultContext ctx, VfsNode file, string? path, SigningCounts counts, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(file.ObjectName) || IsTrusted(StatusOf(ctx, path, ClaimOf(file))))
            return;
        string? sha = await FingerprintOrNullAsync(ctx, file.ObjectName, file.ObjectSha256, cancellationToken);
        if (sha is null)
        {
            counts.Mismatches++;
            return;
        }
        file.ObjectSha256 = sha;
        if (IsTrusted(StatusOf(ctx, path, ClaimOf(file))))
            return;
        EndorseContent(ctx, file);
        counts.Contents++;
    }

    /// <summary>Like <see cref="ConfirmContentAsync"/> for the versions of <paramref name="history"/>. Returns
    /// whether any changed.</summary>
    private static async Task<bool> ConfirmVersionsAsync(VaultContext ctx, FileHistory history, VfsNode? file, SigningCounts counts, CancellationToken cancellationToken)
    {
        bool changed = false;
        foreach (FileVersion version in history.Versions)
        {
            if (IsTrusted(StatusOf(ctx, file?.Path, ClaimOf(history.NodeId, version))))
                continue;
            string? sha = await FingerprintOrNullAsync(ctx, version.ObjectName, version.ObjectSha256, cancellationToken);
            if (sha is null)
            {
                counts.Mismatches++;
                continue;
            }
            version.ObjectSha256 = sha;
            changed = true;
            if (IsTrusted(StatusOf(ctx, file?.Path, ClaimOf(history.NodeId, version))))
                continue;
            EndorseVersion(ctx, history.NodeId, version);
            counts.Versions++;
        }
        return changed;
    }

    /// <summary>The SHA-256 of an object file; <c>null</c> when it differs from the recorded fingerprint.</summary>
    private static async Task<string?> FingerprintOrNullAsync(VaultContext ctx, string objectName, string? recorded, CancellationToken cancellationToken)
    {
        string actual = await VaultObjectStorageService.ComputeFingerprintAsync(GetObjectFilePath(ctx.VaultPath, objectName), cancellationToken);
        return recorded is null || string.Equals(actual, recorded, StringComparison.OrdinalIgnoreCase) ? actual : null;
    }

    /// <summary>After a restore from the trash: tells the user about content below <paramref name="path"/>
    /// that no valid signature covers in its new place.</summary>
    private static void WarnUntrustedBelow(VaultContext ctx, string path)
    {
        if (!ctx.Metadata.PermissionsSigned)
            return;
        int untrusted = EnumerateSubtree(ctx.Index, path).Count(node => node.Type == "file" && !IsTrusted(GetContentStatus(ctx, node)));
        if (untrusted > 0)
            VaultOutput.Warn($"{untrusted} restored file(s) are not covered by a valid signature in their new place and are not handed out. An admin there can confirm them ('confirm --vpath {path}').");
    }

    // --- Views --------------------------------------------------------------------------------

    /// <summary>Whether a read with this command line and these options may hand out unverified content.</summary>
    private static bool AllowUnverified(CommandLine cli, VaultExecutionOptions? options) =>
        cli.Flag("allow-unverified") || options?.AllowUnverifiedContent == true;

    /// <summary>The content status shown for an entry: files in vaults that enforce signatures.</summary>
    private static VaultContentStatus? ContentStatusForView(VaultContext ctx, VfsNode node) =>
        ctx.Metadata.PermissionsSigned && node.Type == "file" ? GetContentStatus(ctx, node) : null;

    /// <summary>Adds what the signatures say to the details of <paramref name="node"/> (files in vaults that
    /// enforce signatures).</summary>
    private static VaultNodeDetails WithSignatures(VaultContext ctx, VfsNode node, VaultNodeDetails details)
    {
        if (node.Type != "file" || !ctx.Metadata.PermissionsSigned)
            return details with { PermissionsSigned = ctx.Metadata.PermissionsSigned };
        string statement = ContentStatement(ctx, node);
        List<string> confirmedBy = (node.ContentEndorsements ?? [])
            .Where(endorsement => VerifySignature(ctx, endorsement.By, EndorseStatement(endorsement.By, endorsement.Utc, statement), endorsement.Signature))
            .Select(endorsement => ResolveUserName(ctx.Index, ctx.Metadata, endorsement.By))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return details with
        {
            PermissionsSigned = ctx.Metadata.PermissionsSigned,
            ContentStatus = GetContentStatus(ctx, node),
            WrittenBy = node.ModifiedBy,
            WrittenByName = node.ModifiedBy is null ? null : ResolveUserName(ctx.Index, ctx.Metadata, node.ModifiedBy),
            ConfirmedBy = confirmedBy
        };
    }
}
