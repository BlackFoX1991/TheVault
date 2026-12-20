using TheVault.Models;
using TheVault.Security;
using TheVault.Services;
using TheVault.Vfs;
using Xunit;

namespace TheVault.Tests;

/// <summary>
/// Signed rights and contents: every member knows the vault password and can rewrite the state, so these
/// tests play such a member (<see cref="VaultService.MutateStateAsInsiderAsync"/>) and check that what he
/// forges is ignored or refused.
/// </summary>
public sealed class SignedPermissionTests
{
    private static string IdOf(TestVault.UserKey user) => CryptoService.Sha256Hex(File.ReadAllText(user.PublicKeyPath));

    private static VaultIdentity Load(TestVault.UserKey user) => VaultIdentity.Load(user.KeyPath, user.Password, allowRawPem: false);

    private static Task Insider(TestVault vault, Action<VaultMetadata, VaultIndex> mutate, bool commit = true) =>
        VaultService.MutateStateAsInsiderAsync(vault.VaultPath, vault.VaultPassword, mutate, commit);

    private static async Task<T> Peek<T>(TestVault vault, Func<VaultMetadata, VaultIndex, T> read)
    {
        T result = default!;
        await Insider(vault, (metadata, index) => result = read(metadata, index), commit: false);
        return result;
    }

    private static Task<VaultVerificationReport> VerifyAsync(TestVault vault) =>
        new VaultService().VerifyReportAsync(vault.Cli("verify"));

    private static async Task<string> GrantAsync(TestVault vault, string vpath, TestVault.UserKey user, string rights, TestVault.UserKey? by = null)
    {
        (string, string)[] options = [("vpath", vpath), ("user-public", user.PublicKeyPath), ("rights", rights), ("name", user.Name)];
        if (by is null)
            await vault.RunAsync("grant", options);
        else
            await vault.RunAsAsync(by, "grant", options);
        return IdOf(user);
    }

    /// <summary>A grant on <paramref name="node"/> signed by <paramref name="signer"/>, as an insider writes it.</summary>
    private static GrantSignature Sign(VaultMetadata metadata, VfsNode node, string user, List<string> rights, VaultIdentity signer, string signerId, bool creator = false)
    {
        string utc = DateTimeOffset.UtcNow.ToString("O");
        return new GrantSignature
        {
            By = signerId,
            Utc = utc,
            Creator = creator,
            Signature = signer.Sign(VaultService.GrantStatement(metadata.VaultId, node.Id, user, rights, creator, signerId, utc))
        };
    }

    [Fact]
    public async Task NewVault_SignsRights_AndBindsNodeIdsToTheirCreator()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.RunAsync("mkdir", ("vpath", "/root/a"));
        await vault.WriteTextAsync("/root/a/f.txt", "x");

        await Insider(vault, (metadata, index) =>
        {
            Assert.True(metadata.PermissionsSigned);
            foreach (string path in new[] { "/root/a", "/root/a/f.txt" })
            {
                VfsNode node = index.Nodes[path];
                Assert.Equal(metadata.OwnerId, node.CreatedBy);
                Assert.Equal(VaultService.CreatedNodeId(metadata.VaultId, node.CreatedBy!, node.CreatorNonce!), node.Id);
            }
            VfsNode file = index.Nodes["/root/a/f.txt"];
            Assert.Matches("^[0-9a-f]{64}$", file.ObjectSha256!);
            Assert.False(string.IsNullOrEmpty(file.ContentSignature));
        }, commit: false);

        VaultVerificationReport report = await VerifyAsync(vault);
        Assert.True(report.PermissionsSigned);
        Assert.Equal(0, report.RejectedGrants + report.RejectedContent + report.RejectedVersions);
    }

    [Fact]
    public async Task ForgedFolderGrant_WithoutSignature_IsIgnored()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        await vault.RunAsync("mkdir", ("vpath", "/root/shared"));
        await vault.RunAsync("mkdir", ("vpath", "/root/secret"));
        string bobId = await GrantAsync(vault, "/root/shared", bob, "read,list");

        await Insider(vault, (_, index) => index.Nodes["/root/secret"].Acl[bobId] = ["admin"]);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => vault.RunAsAsync(bob, "ls", ("vpath", "/root/secret")));
        TestVault.UserKey carol = await vault.CreateUserKeyAsync("carol");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GrantAsync(vault, "/root/secret", carol, "read", by: bob));

        // What is written there afterwards gets no key for him.
        await vault.WriteTextAsync("/root/secret/plan.txt", "plan");
        Assert.False(await Peek(vault, (_, index) => index.Nodes["/root/secret/plan.txt"].KeySlots.ContainsKey(bobId)));
        Assert.Equal(1, (await VerifyAsync(vault)).RejectedGrants);
    }

    [Fact]
    public async Task SelfSignedGrant_AndClaimToHaveCreatedAFolder_GiveNoAccess()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        await vault.RunAsync("mkdir", ("vpath", "/root/secret"));
        // Bob may create in /root, nothing more.
        string bobId = await GrantAsync(vault, "/root", bob, "create");
        using VaultIdentity bobKey = Load(bob);

        // A grant he signs himself, without being admin.
        await Insider(vault, (metadata, index) =>
        {
            VfsNode secret = index.Nodes["/root/secret"];
            secret.Acl[bobId] = ["read", "list", "admin"];
            secret.AclGrants![bobId] = Sign(metadata, secret, bobId, secret.Acl[bobId], bobKey, bobId);
        });
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => vault.RunAsAsync(bob, "ls", ("vpath", "/root/secret")));

        // Rewriting the folder as one he created (its id derived from him) is worth the delete right only.
        await Insider(vault, (metadata, index) =>
        {
            VfsNode secret = index.Nodes["/root/secret"];
            secret.CreatedBy = bobId;
            secret.CreatorNonce = "00112233445566778899aabbccddeeff";
            secret.Id = VaultService.CreatedNodeId(metadata.VaultId, bobId, secret.CreatorNonce);
            secret.Acl[bobId] = ["read", "write", "create", "delete", "list", "admin"];
            secret.AclGrants![bobId] = Sign(metadata, secret, bobId, secret.Acl[bobId], bobKey, bobId, creator: true);
        });
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => vault.RunAsAsync(bob, "ls", ("vpath", "/root/secret")));
        await vault.WriteTextAsync("/root/secret/plan.txt", "plan");
        Assert.False(await Peek(vault, (_, index) => index.Nodes["/root/secret/plan.txt"].KeySlots.ContainsKey(bobId)));
    }

    [Fact]
    public async Task UserWhoCreatesAFolder_GetsNoMoreThanTheFolderAboveGives()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        TestVault.UserKey carol = await vault.CreateUserKeyAsync("carol");
        await vault.RunAsync("mkdir", ("vpath", "/root/team"));
        await GrantAsync(vault, "/root/team", bob, "read,write,list");

        await vault.RunAsAsync(bob, "mkdir", ("vpath", "/root/team/mine"));
        await vault.RunAsAsync(bob, "write", ("vpath", "/root/team/mine/note.txt"), ("text", "by bob"));
        Assert.Equal("by bob", await vault.ReadTextAsAsync(bob, "/root/team/mine/note.txt"));
        Assert.Equal("by bob", await vault.ReadTextAsync("/root/team/mine/note.txt"));

        // Sharing needs admin from above; creating the folder does not make him its admin.
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GrantAsync(vault, "/root/team/mine", carol, "read", by: bob));
        await vault.RunAsAsync(bob, "delete", ("vpath", "/root/team/mine"));
    }

    [Fact]
    public async Task AdminChain_IsAccepted_AndSurvivesTheAdminBeingRemoved()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        TestVault.UserKey alice = await vault.CreateUserKeyAsync("alice");
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        await vault.RunAsync("mkdir", ("vpath", "/root/team"));
        await vault.RunAsync("mkdir", ("vpath", "/root/team/sub"));
        string aliceId = await GrantAsync(vault, "/root/team", alice, "admin");
        await GrantAsync(vault, "/root/team/sub", bob, "read,list", by: alice);
        await vault.WriteTextAsync("/root/team/sub/f.txt", "for bob");
        Assert.Equal("for bob", await vault.ReadTextAsAsync(bob, "/root/team/sub/f.txt"));

        // Alice leaves: the grant she gave is signed again by the owner, so Bob keeps it.
        await vault.RunAsync("revoke", ("vpath", "/root/team"), ("user", aliceId));
        await vault.WriteTextAsync("/root/team/sub/f.txt", "still for bob");
        Assert.Equal("still for bob", await vault.ReadTextAsAsync(bob, "/root/team/sub/f.txt"));
        Assert.Equal(0, (await VerifyAsync(vault)).RejectedGrants);
    }

    [Fact]
    public async Task MutualAdminGrants_WithoutAnAdminAbove_AreRejected()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        TestVault.UserKey alice = await vault.CreateUserKeyAsync("alice");
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        await vault.RunAsync("mkdir", ("vpath", "/root/x"));
        await vault.RunAsync("mkdir", ("vpath", "/root/visible"));
        string aliceId = await GrantAsync(vault, "/root/visible", alice, "read,list");
        string bobId = await GrantAsync(vault, "/root/visible", bob, "read,list");
        using VaultIdentity aliceKey = Load(alice);
        using VaultIdentity bobKey = Load(bob);

        await Insider(vault, (metadata, index) =>
        {
            VfsNode x = index.Nodes["/root/x"];
            x.Acl[aliceId] = ["admin"];
            x.Acl[bobId] = ["admin"];
            x.AclGrants![aliceId] = Sign(metadata, x, aliceId, x.Acl[aliceId], bobKey, bobId);
            x.AclGrants[bobId] = Sign(metadata, x, bobId, x.Acl[bobId], aliceKey, aliceId);
        });

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => vault.RunAsAsync(bob, "ls", ("vpath", "/root/x")));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => vault.RunAsAsync(alice, "ls", ("vpath", "/root/x")));
        Assert.Equal(2, (await VerifyAsync(vault)).RejectedGrants);
    }

    /// <summary>Bob, who may only read, encrypts other content under the file key he knows and points the
    /// file at it.</summary>
    private static async Task SlipInContentAsync(TestVault vault, TestVault.UserKey bob, string vpath, string text, bool signAsHimself)
    {
        string bobId = IdOf(bob);
        using VaultIdentity bobKey = Load(bob);
        (KeySlot slot, string vaultId) = await Peek(vault, (metadata, index) => (index.Nodes[vpath].KeySlots[bobId], metadata.VaultId));
        byte[] fileKey = bobKey.UnwrapFileKey(slot);
        byte[] content = System.Text.Encoding.UTF8.GetBytes(text);
        string objectName = VaultObjectStorageService.CreateObjectName();
        string bindingId = VaultObjectStorageService.CreateBindingId();
        string sha = await VaultObjectStorageService.WriteObjectFromBytesAsync(content, Path.Combine(vault.VaultPath, "objects", objectName),
            bindingId, vpath, fileKey, compress: false, CancellationToken.None);

        await Insider(vault, (_, index) =>
        {
            VfsNode file = index.Nodes[vpath];
            file.ObjectName = objectName;
            file.ObjectBindingId = bindingId;
            file.Size = content.LongLength;
            if (signAsHimself)
            {
                file.ObjectSha256 = sha;
                file.ModifiedBy = bobId;
                file.ContentEndorsements = null;
                file.ContentSignature = bobKey.Sign(VaultService.ContentStatement(vaultId, file.Id, file.Size, file.WrittenUtc, bobId, sha));
            }
        });
    }

    [Fact]
    public async Task ContentSlippedInByAReader_ThatKeepsTheWritersSignature_FailsTheFingerprint()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        await vault.RunAsync("mkdir", ("vpath", "/root/shared"));
        await GrantAsync(vault, "/root/shared", bob, "read,list");
        await vault.WriteTextAsync("/root/shared/doc.txt", "original");

        // Same length, so the size in the signed statement still fits: only the fingerprint tells.
        await SlipInContentAsync(vault, bob, "/root/shared/doc.txt", "FORGED!!", signAsHimself: false);

        InvalidDataException ex = await Assert.ThrowsAsync<InvalidDataException>(() => vault.ReadTextAsync("/root/shared/doc.txt"));
        Assert.Contains("fingerprint", ex.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<InvalidDataException>(() => VerifyAsync(vault));
    }

    [Fact]
    public async Task ContentSlippedInByAReader_SignedByHimself_IsRefused_UnlessAllowed()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        await vault.RunAsync("mkdir", ("vpath", "/root/shared"));
        await GrantAsync(vault, "/root/shared", bob, "read,list");
        await vault.WriteTextAsync("/root/shared/doc.txt", "original");

        await SlipInContentAsync(vault, bob, "/root/shared/doc.txt", "forged", signAsHimself: true);

        VaultUnverifiedContentException ex = await Assert.ThrowsAsync<VaultUnverifiedContentException>(() => vault.ReadTextAsync("/root/shared/doc.txt"));
        Assert.Equal(VaultContentStatus.Invalid, ex.Status);
        byte[] allowed = await new VaultService().ReadFileBytesAsync(vault.Cli("cat", ("vpath", "/root/shared/doc.txt"), ("allow-unverified", "true")));
        Assert.Equal("forged", System.Text.Encoding.UTF8.GetString(allowed));

        VaultVerificationReport report = await VerifyAsync(vault);
        Assert.Equal(1, report.RejectedContent);

        // A copy would sign it as the copier's: refused as well.
        await Assert.ThrowsAsync<VaultUnverifiedContentException>(() => vault.RunAsync("copy", ("from", "/root/shared/doc.txt"), ("to", "/root/doc-copy.txt")));
    }

    [Fact]
    public async Task WriterWhoLosesTheWriteRight_KeepsHisContentValid()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        await vault.RunAsync("mkdir", ("vpath", "/root/team"));
        string bobId = await GrantAsync(vault, "/root/team", bob, "read,write,list");
        await vault.RunAsAsync(bob, "write", ("vpath", "/root/team/a.txt"), ("text", "by bob"));

        await GrantAsync(vault, "/root/team", bob, "read,list");
        Assert.Equal("by bob", await vault.ReadTextAsync("/root/team/a.txt"));
        Assert.Equal("by bob", await vault.ReadTextAsAsync(bob, "/root/team/a.txt"));

        await vault.RunAsync("revoke", ("vpath", "/root/team"), ("user", bobId));
        Assert.Equal("by bob", await vault.ReadTextAsync("/root/team/a.txt"));
        Assert.Equal(0, (await VerifyAsync(vault)).RejectedContent);
    }

    [Fact]
    public async Task Versions_KeepTheirWriter_AndAForgedWriterIsRefused()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        await vault.RunAsync("mkdir", ("vpath", "/root/team"));
        string bobId = await GrantAsync(vault, "/root/team", bob, "read,write,list");
        await vault.WriteTextAsync("/root/team/a.txt", "v1 by owner");
        await vault.RunAsAsync(bob, "write", ("vpath", "/root/team/a.txt"), ("text", "v2 by bob"));

        VaultFileHistoryView history = await new VaultService().GetHistoryAsync(vault.Cli("history", ("vpath", "/root/team/a.txt")));
        string ownerId = (await Peek(vault, (metadata, _) => metadata.OwnerId));
        Assert.Equal(bobId, history.CurrentWrittenBy);
        Assert.Equal(ownerId, Assert.Single(history.Versions).WrittenBy);
        using (var stream = new MemoryStream())
        {
            await new VaultService().ExportVersionToStreamAsync(vault.Cli("export", ("vpath", "/root/team/a.txt"), ("version", "1")), stream);
            Assert.Equal("v1 by owner", System.Text.Encoding.UTF8.GetString(stream.ToArray()));
        }

        // Claiming the version was Bob's breaks its signature.
        await Insider(vault, (_, index) =>
        {
            string nodeId = index.Nodes["/root/team/a.txt"].Id;
            FileHistory fileHistory = index.History.Get(nodeId)!;
            fileHistory.Versions[0].ModifiedBy = bobId;
            index.History.Set(fileHistory);
        });
        await Assert.ThrowsAsync<VaultUnverifiedContentException>(() =>
            new VaultService().ExportVersionToStreamAsync(vault.Cli("export", ("vpath", "/root/team/a.txt"), ("version", "1")), Stream.Null));
        Assert.Equal(1, (await VerifyAsync(vault)).RejectedVersions);
    }

    [Fact]
    public async Task CopiedFolder_DoesNotCarryAForgedGrant()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        TestVault.UserKey carol = await vault.CreateUserKeyAsync("carol");
        await vault.RunAsync("mkdir", ("vpath", "/root/src"));
        await vault.RunAsync("mkdir", ("vpath", "/root/other"));
        string bobId = await GrantAsync(vault, "/root/src", bob, "read,list");
        string carolId = await GrantAsync(vault, "/root/other", carol, "read,list");
        await vault.WriteTextAsync("/root/src/a.txt", "a");

        await Insider(vault, (_, index) => index.Nodes["/root/src"].Acl[carolId] = ["read", "list"]);
        await vault.RunAsync("copy", ("from", "/root/src"), ("to", "/root/copy"));

        (bool bobInAcl, bool carolInAcl, bool carolHasKey) = await Peek(vault, (_, index) => (
            index.Nodes["/root/copy"].Acl.ContainsKey(bobId),
            index.Nodes["/root/copy"].Acl.ContainsKey(carolId),
            index.Nodes["/root/copy/a.txt"].KeySlots.ContainsKey(carolId)));
        Assert.True(bobInAcl);
        Assert.False(carolInAcl);
        Assert.False(carolHasKey);
        Assert.Equal("a", await vault.ReadTextAsAsync(bob, "/root/copy/a.txt"));
    }

    [Fact]
    public async Task Confirm_LetsAnAdminVouchForUnsignedContent()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        await vault.RunAsync("mkdir", ("vpath", "/root/team"));
        await GrantAsync(vault, "/root/team", bob, "read,list");
        await vault.WriteTextAsync("/root/team/a.txt", "a");
        await Insider(vault, (_, index) => index.Nodes["/root/team/a.txt"].ContentSignature = null);

        VaultUnverifiedContentException ex = await Assert.ThrowsAsync<VaultUnverifiedContentException>(() => vault.ReadTextAsync("/root/team/a.txt"));
        Assert.Equal(VaultContentStatus.Unsigned, ex.Status);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            new VaultService().ConfirmAsync(vault.CliAs(bob, "confirm", ("vpath", "/root/team"))));

        VaultSignatureResult result = await new VaultService().ConfirmAsync(vault.Cli("confirm", ("vpath", "/root/team")));
        Assert.Equal(1, result.Contents);
        Assert.Equal("a", await vault.ReadTextAsAsync(bob, "/root/team/a.txt"));
    }

    [Fact]
    public async Task TurningTheChecksOff_IsDetectedByTheAnchor()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        await vault.WriteTextAsync("/root/a.txt", "a");

        await Insider(vault, (metadata, _) => metadata.PermissionsSigned = false);

        InvalidDataException ex = await Assert.ThrowsAsync<InvalidDataException>(() => vault.RunAsync("ls", ("vpath", "/root")));
        Assert.Contains("Signatures turned off", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SignPermissions_TurnsTheChecksOnForAnOlderVault()
    {
        using TestVault vault = TestVault.CreateFromFixture("v0.8");
        Assert.False(await Peek(vault, (metadata, _) => metadata.PermissionsSigned));
        string bobId = IdOf(vault.FixtureBob);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            new VaultService().SignPermissionsAsync(vault.CliAs(vault.FixtureBob, "sign-permissions")));

        VaultSignatureResult result = await new VaultService().SignPermissionsAsync(vault.Cli("sign-permissions"));

        Assert.True(result.Grants >= 1);
        Assert.Equal(3, result.Contents);
        Assert.Equal(0, result.Mismatches);
        Assert.True(await Peek(vault, (metadata, _) => metadata.PermissionsSigned));
        Assert.Equal("shared text", await vault.ReadTextAsAsync(vault.FixtureBob, "/root/shared/a.txt"));
        Assert.Equal("nested text", await vault.ReadTextAsAsync(vault.FixtureBob, "/root/shared/deep/er/nested.txt"));
        Assert.Equal("top secret", await vault.ReadTextAsync("/root/private/secret.txt"));
        VaultVerificationReport report = await VerifyAsync(vault);
        Assert.Equal(0, report.RejectedGrants + report.RejectedContent);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new VaultService().SignPermissionsAsync(vault.Cli("sign-permissions")));

        // From now on a forged grant is ignored, and switching the checks off is noticed.
        await Insider(vault, (_, index) => index.Nodes["/root/private"].Acl[bobId] = ["read", "list"]);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => vault.ReadTextAsAsync(vault.FixtureBob, "/root/private/secret.txt"));
        await Insider(vault, (metadata, _) => metadata.PermissionsSigned = false);
        await Assert.ThrowsAsync<InvalidDataException>(() => vault.ReadTextAsync("/root/shared/a.txt"));
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SignatureCheckCollection
{
    public const string Name = "Signature checks (process-wide counter)";
}

/// <summary>Signature checks are counted process-wide, so this runs alone.</summary>
[Collection(SignatureCheckCollection.Name)]
public sealed class SignatureCacheTests
{
    [Fact]
    public async Task SecondListing_ChecksNoSignatureAgain()
    {
        using TestVault vault = await TestVault.CreateInitializedAsync();
        TestVault.UserKey bob = await vault.CreateUserKeyAsync("bob");
        await vault.RunAsync("mkdir", ("vpath", "/root/team"));
        await vault.RunAsync("grant", ("vpath", "/root/team"), ("user-public", bob.PublicKeyPath), ("rights", "read,list"), ("name", "bob"));
        for (int i = 0; i < 5; i++)
            await vault.WriteTextAsync($"/root/team/f{i}.txt", "x");

        await vault.RunAsAsync(bob, "ls", ("vpath", "/root/team"));
        long before = VaultService.SignatureChecks;
        await vault.RunAsAsync(bob, "ls", ("vpath", "/root/team"));
        Assert.Equal(before, VaultService.SignatureChecks);
    }
}
