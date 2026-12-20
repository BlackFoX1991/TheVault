namespace TheVault.Models;

/// <summary>Result of <c>sign-permissions</c> (owner) or <c>confirm</c> (admin).</summary>
/// <param name="Grants">Grants signed.</param>
/// <param name="Contents">File contents confirmed (current content, also of items in the trash).</param>
/// <param name="Versions">Earlier versions confirmed.</param>
/// <param name="Mismatches">Objects that do not match the fingerprint recorded for them: left unconfirmed.</param>
public sealed record VaultSignatureResult(int Grants, int Contents, int Versions, int Mismatches);
