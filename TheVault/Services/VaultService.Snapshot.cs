using System.Security.Cryptography;
using System.Text;

namespace TheVault.Services;

public sealed partial class VaultService
{
    /// <summary>
    /// Reads the subtree below <c>--vpath</c> (a directory the caller may list) in one context load. Follows
    /// the <c>list</c> permission model of <see cref="BrowseDirectoryAsync"/>: a directory the caller may not
    /// list is reported, but not descended into.
    /// </summary>
    public async Task<VaultSnapshot> GetSnapshotAsync(CommandLine cli, CancellationToken cancellationToken = default)
    {
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        string root = VfsPath.Normalize(cli.Get("vpath", "/"));
        EnsureDirectory(ctx.Index, root);
        EnsureRight(ctx, root, "list");

        List<VaultSnapshotEntry> entries = new List<VaultSnapshotEntry> { SnapshotEntry(ctx, GetExistingNode(ctx.Index, root)) };
        Stack<string> pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string directory = pending.Pop();
            foreach (VfsNode child in EnumerateChildren(ctx.Index, directory).OrderBy(node => node.Name, StringComparer.OrdinalIgnoreCase))
            {
                VaultSnapshotEntry entry = SnapshotEntry(ctx, child);
                entries.Add(entry);
                if (entry.IsDirectory && entry.CanList)
                {
                    pending.Push(child.Path);
                }
            }
        }

        return new VaultSnapshot(root, entries);
    }

    /// <summary>
    /// Decrypts the file <c>--vpath</c> into <paramref name="destination"/>, chunk by chunk, with the same
    /// read right and length checks as an export to a file. The destination is not closed.
    /// </summary>
    public async Task ExportToStreamAsync(CommandLine cli, Stream destination, VaultExecutionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(destination);
        CancellationToken cancellationToken = GetCancellationToken(options);
        await using IAsyncDisposable access = await AcquireReadAccessAsync(cli, cancellationToken);
        using VaultContext ctx = await LoadContextAsync(cli, cancellationToken);
        string vpath = VfsPath.Normalize(cli.Need("vpath"));
        VfsNode node = GetExistingNode(ctx.Index, vpath);
        if (node.Type != "file")
        {
            throw new InvalidOperationException("Virtual path is not a file: " + vpath);
        }

        EnsureRight(ctx, vpath, "read");
        EnsureTrustedContent(ctx, node, AllowUnverified(cli, options));
        byte[] fileKey = GetFileKeyForActor(ctx, node);
        try
        {
            string objectName = node.ObjectName ?? throw new InvalidDataException("File object missing.");
            if (!string.IsNullOrWhiteSpace(node.ObjectBindingId) && !VaultObjectStorageService.IsLegacyObjectName(objectName))
            {
                await VaultObjectStorageService.ReadObjectToStreamAsync(GetObjectFilePath(ctx.VaultPath, objectName), destination,
                    node.ObjectBindingId, fileKey, node.Size, cancellationToken, null, options?.MaxDegreeOfParallelism, node.ObjectSha256);
                return;
            }

            EncryptedPacket packet = await LoadLegacyObjectAsync(ctx.VaultPath, objectName, cancellationToken, node.ObjectSha256);
            byte[] bytes = VaultCompressionService.ReadDecryptedFilePacket(fileKey, vpath, packet);
            try
            {
                if (bytes.LongLength != node.Size)
                {
                    throw new InvalidDataException("The file length does not match the vault metadata: " + vpath);
                }
                await destination.WriteAsync(bytes, cancellationToken);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(fileKey);
        }
    }

    private static VaultSnapshotEntry SnapshotEntry(VaultContext ctx, VfsNode node)
    {
        bool directory = node.Type == "dir";
        return new VaultSnapshotEntry(
            node.Path, node.Name, node.Type, directory ? 0 : node.Size, node.ModifiedUtc, Revision(node),
            CanRead: !directory && HasRight(ctx, node.Path, "read"),
            CanWrite: !directory && HasRight(ctx, node.Path, "write"),
            CanList: directory && HasRight(ctx, node.Path, "list"),
            CanCreate: directory && HasRight(ctx, node.Path, "create"),
            CanDelete: HasRight(ctx, node.Path, "delete"));
    }

    /// <summary>Opaque version: node identity plus its current object. Writing stores a new object (new
    /// name), so the revision changes; moving keeps node and object, so it stays. Grants and revokes touch
    /// only key slots and leave it unchanged.</summary>
    internal static string Revision(VfsNode node)
    {
        string material = node.Id + "\n" + (node.ObjectName ?? "");
        Span<byte> digest = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(material), digest);
        return Convert.ToHexStringLower(digest[..16]);
    }
}
