# Vault format

This document describes what TheVault writes to disk, precisely enough to review the format or to read
a vault without TheVault. It covers metadata version 13 (RSA) and 14 (Post-quantum), object format v5
and signed rights. [ARCHITECTURE.md](ARCHITECTURE.md) explains why the format is built this way; where
both describe the same thing, the source code is authoritative.

Conventions:

- Text is UTF-8. JSON is written by `System.Text.Json`; *compact* means without indentation, *pretty*
  with it. Binary values in JSON are Base64; hashes and ids are lower-case hex unless noted.
- `HKDF(key, label)` is HKDF-SHA256 with an empty salt, the UTF-8 label as info and 32 bytes of output.
- `SIV(key, plaintext, aad)` is AES-256-GCM-SIV (RFC 8452) with a random 96-bit nonce and a 128-bit
  tag, under the key `HKDF(key, "TheVault.PacketKey:v1:AES-256-GCM-SIV")`.
- `<vaultId>` is the 32-hex-digit vault id from `vault.json`.
- Integers in binary headers are 32-bit little-endian.

## Folder

```
vault.json                      metadata, the single commit point
index-<tag>.enc                 encrypted index (user table)
segments/<name>-<tag>.seg       one encrypted folder listing each
history/<hash>-<tag>.rec        encrypted version list of one file
trash/<hash>-<tag>.rec          encrypted trash entry
objects/<32 hex>.blob           encrypted file content
journal/journal.log             encrypted audit journal (or the file vault.json names)
keys/<name>.key.json            encrypted private-key container
keys/<name>.key.pub.pem         public key
keys/<name>.key.anchors.json    anti-rollback anchor of that key
```

State files (index, segments, records) are never changed in place: a changed one is written under a
new name, and `vault.json` names the current ones. `<tag>` is derived from the file's digest in the
freshness manifest; files the manifest does not name are never read.

## Keys

| Key | Derivation | Used for |
|---|---|---|
| Vault key | Argon2id(password, salt, iterations, memory, lanes) from `vault.json` `kdf`, 32 bytes | everything below |
| Index | the vault key | `SIV`, AAD `TheVault.Index:<vaultId>` |
| Segment key | `HKDF(vault key, "TheVault.SegmentKey:v1:<vaultId>")` | `SIV`, AAD `TheVault.Segment:<vaultId>:<name>` |
| Segment name key | `HKDF(vault key, "TheVault.SegmentName:v1:<vaultId>")` | `<name>` = hex HMAC-SHA256 of the folder path |
| Record key | `HKDF(vault key, "TheVault.RecordKey:v1:<vaultId>")` | `SIV`, AAD `TheVault.Record:<kind>:<vaultId>:<key>` (`h` history, `t` trash) |
| Journal key | `HKDF(vault key, "TheVault.JournalKey:v1:<vaultId>")` | `SIV` per journal line, AAD `TheVault.Journal:<vaultId>` |
| Metadata MAC key | `HKDF(vault key, "TheVault.MetadataMac:v1:<vaultId>")` | HMAC-SHA256 of `vault.json` |
| Confidential metadata | the vault key | `SIV`, AAD `TheVault.Meta:<vaultId>` |
| Anchor MAC key | `HKDF(anchor secret, "TheVault.AnchorMac:v3:<vaultId>")` | anchor entries |
| File key | 32 random bytes per file and write | wrapped per user in a key slot |
| Object key | `HKDF(file key, "TheVault.ObjectKey:v3:<bindingId>")` | the chunks of one object |

## Encrypted JSON documents

Index, segments, records, journal lines and the confidential metadata are JSON packets:

```json
{ "Algorithm": "AES-256-GCM-SIV", "CompressionAlgorithm": "none", "UncompressedSize": null,
  "NonceBase64": "...", "TagBase64": "...", "CipherBase64": "...", "AadBase64": null }
```

The plaintext is compact JSON padded with spaces to `max(256, Padmé(length))` bytes (see *Objects*);
readers strip trailing spaces. Older vaults also hold `AES-256-GCM` packets, which TheVault reads but
no longer writes.

## vault.json

Public fields (pretty JSON): `Format` (`TheVault`), `Version`, `VaultId`, `IndexFile`, `Kdf`,
`EncryptedMeta` (a packet, see above) and `MetadataMacBase64`.

`MetadataMacBase64` is HMAC-SHA256 under the metadata MAC key over the pretty JSON of the whole
document with `MetadataMacBase64` set to `null`. A wrong password and any change to the file fail it.

The confidential fields inside `EncryptedMeta` (compact JSON):

| Field | Meaning |
|---|---|
| `CreatedUtc`, `Name` | creation time, optional display name |
| `OwnerId`, `OwnerPublicPem` | the owner; the id is checked against the key (see *User ids*) |
| `ContentCompression` | whether new objects may be LZMA2-compressed |
| `Generation` | grows with every commit |
| `StateDigests` | freshness manifest: `index`, `<segment name>`, `h:<nodeId>`, `t:<trashId>` -> SHA-256 of the packet |
| `JournalFile`, `JournalLength`, `JournalCount`, `JournalHeadHash` | the committed journal: file, bytes, entries, chain head |
| `NodeCount` | maintained node count |
| `AnchorSecret` | 32 random bytes for the anchor MAC (survives password rotation) |
| `Lineage`, `LastRestore` | line of states of a restored copy, and where it came from |
| `LastCommitUtc` | clock of the computer that committed last |
| `PendingObjectDeletes` | objects the last commit stopped using; the next commit deletes them |
| `PermissionsSigned` | signed rights and contents are enforced (see *Signatures*) |

## User ids

A user id is the hex SHA-256 of the user's public key PEM with line breaks normalized to `\n`, trimmed,
plus one `\n`. Every public key stored in the vault (user table, owner) is checked against its id when
it is used, so a key cannot be swapped without changing the id. RSA keys are 3072-bit by default. The
Post-quantum profile stores an ML-KEM-768 and an ML-DSA-65 key in one PEM bundle under one id.

## Index and segments

The index holds the user table (`Users`: id -> `{Id, Name, PublicPem}`) and, in layout 1, the nodes.
Each folder's direct children are one segment: `{ "DirPath": "/root/docs", "Children": [ <node>, ... ] }`.
A segment must belong to the folder its name was derived from, and every child must be a direct child
of that folder; anything else is refused as damaged.

A node:

| Field | Meaning |
|---|---|
| `Id` | 32 hex digits; for nodes created with signatures `hex(SHA-256("TheVault.Node:v1|<vaultId>|<creator>|<nonce>"))[0..32]` |
| `Type`, `Name`, `Path`, `ParentPath` | `dir` or `file`, and where it is |
| `CreatedUtc`, `ModifiedUtc` | times (ISO 8601) |
| `CreatedBy`, `CreatorNonce` | the creator and the nonce the id was derived from |
| `Acl` | folders: user id -> rights |
| `AclGrants` | folders: user id -> grant signature (see *Signatures*) |
| `ObjectName`, `ObjectBindingId`, `Size` | files: the object, its binding id (32 hex) and the content length |
| `WrittenUtc`, `ModifiedBy` | files: when and by whom the content was written |
| `ObjectSha256`, `ContentSignature`, `ContentEndorsements` | files: the content statement (see *Signatures*) |
| `KeySlots` | files: user id -> key slot |

Rights are `read`, `write`, `create`, `delete`, `list`, `admin`, `owner`. `admin` and `owner` imply every
right, `write` implies `create`, `read` implies `list`. The vault owner holds every right everywhere.

A key slot: `{ "Algorithm", "WrappedKeyBase64", "Rights", "Origin", "Grant" }`. `Origin` is `Direct`
(granted on the file) or `Inherited` (from the folders above). RSA vaults wrap the file key with
RSA-OAEP-SHA256. Post-quantum vaults encapsulate with ML-KEM-768, derive a key with HKDF-SHA256
(label `TheVault.FileKeyWrap:v2:ML-KEM-768:HKDF-SHA256:AES-256-GCM-SIV`) and wrap with AES-256-GCM-SIV.

## History and trash records

A history record (`h`, keyed by node id) is `{ "NodeId", "Versions": [ ... ] }`, oldest first. A version
keeps `ObjectName`, `ObjectBindingId`, `Size`, `ModifiedUtc`, `ModifiedBy`, `KeySlots` and the content
statement it had as the current content (`WrittenUtc`, `ObjectSha256`, `ContentSignature`,
`ContentEndorsements`). A trash record (`t`, keyed by a random id) holds the deleted nodes and the
histories of their files.

## Objects (format v5)

```
"TVOB"  version (1 byte, 5)  3 zero bytes  chunkCount (int32)
chunk*: nonceLength (int32)  tagLength (int32)  cipherLength (int32)  nonce  tag  ciphertext
```

- The content is padded to `max(1024, Padmé(size))` bytes and cut into 4 MiB chunks; content fills the
  chunks from the front, so the last chunk (or two) may hold only padding. The object reveals only the
  padded size class; the exact size is in the node.
- Padmé(L) for L ≥ 2: E = ⌊log2 L⌋, S = ⌊log2 E⌋ + 1, Z = E − S; round L up to a multiple of 2^Z.
  This wastes at most about 12 % and leaves O(log log L) bits of the length.
- Chunk plaintext: compression id (1 byte: 0 none, 1 LZMA2), content length (int32), payload length
  (int32), payload, zero bytes up to the chunk's capacity. The payload is the chunk's content, LZMA2-
  compressed when the vault allows compression, the chunk holds at least 8 KiB and the file's extension
  is not one of the already-compressed types.
- Each chunk is AES-256-GCM-SIV under the object key with AAD `TheVault.Object:v5:<bindingId>:<index>/<count>`,
  so chunks cannot be reordered, moved to another object or dropped.
- A reader checks that every chunk's content length fits the size in the node, that content is
  contiguous, and that nothing follows the last chunk.

Formats 1 to 4 (with the size in the header) remain readable; `upgrade-objects` rewrites them as v5.

## Journal

One encrypted packet per line (JSONL). An entry:

```json
{ "Id", "TimeUtc", "Type", "Path", "ActorId", "OperationJson", "Sequence", "PrevHash", "SignatureBase64" }
```

The signed payload is the compact JSON
`{"v":<vaultId>,"seq":…,"prev":…,"actor":…,"type":…,"path":…,"time":…,"op":…}`. The actor signs it
with RSA-PSS-SHA256 or ML-DSA-65. An entry's hash is Base64 SHA-256 of that payload; `PrevHash` of the
first entry is Base64 SHA-256 of `TheVault.JournalGenesis:v1:<vaultId>`. `vault.json` anchors the count
and the hash of the last committed entry, and bytes past `JournalLength` are not part of the journal.

## Signatures

Statements are UTF-8 strings signed with the signer's key (RSA-PSS-SHA256 or ML-DSA-65); the signature
is stored in Base64. User ids and rights are lower case; rights are sorted ordinally and joined with `,`.

```
TheVault.Grant:v1|<vaultId>|<nodeId>|<user>|<rights>|<"creator" or empty>|<by>|<utc>
TheVault.Content:v1|<vaultId>|<nodeId>|<size>|<writtenUtc>|<writer>|<objectSha256>
TheVault.Endorse:v1|<by>|<utc>|<content statement>
TheVault.Retention:v1:<vaultId>:<maxVersions>:<intervalMinutes>:<trashDays>   (owner)
```

- **Grant signature** (`AclGrants[user]`, `KeySlot.Grant`): `{ "By", "Utc", "Creator", "Signature" }`.
- **Content statement**: `ObjectSha256` is the SHA-256 of the object file as written; `ContentSignature`
  is the writer's (`ModifiedBy`) signature of the statement.
- **Endorsement** (`ContentEndorsements[]`): `{ "By", "Utc", "Signature" }`, a confirmation of the content
  statement by someone else.

When `PermissionsSigned` is set, a reader evaluates them as follows:

1. **Folder rights** are computed from the root down. On each folder, a grant is valid when its signature
   verifies and the granter is the owner, holds `admin` through valid grants above, or holds `admin`
   through another valid grant on the same folder (repeated until nothing changes; a grant never
   justifies itself). A *creator grant* (by = user = `CreatedBy`, node id derived from the creator and
   `CreatorNonce`, `create` right in the parent) is valid but is worth only `delete`. Grants for the owner
   need no signature. A folder's valid rights are those of its parent plus its own valid grants.
2. **File rights** are the valid rights of its folder plus its valid direct grants (same rules).
   Inherited key slots carry no signature: they count only while the folder rights back them.
3. **Content** is *valid* when the writer's signature verifies and the writer holds `write` on the file
   now; *endorsed* when an endorsement verifies and its signer holds `admin` on the file now; otherwise
   *unsigned* (no signature, no endorsement) or *invalid*. Earlier versions are judged the same way.
4. Reading content checks the SHA-256 of the object file against `ObjectSha256`. Content that is not
   valid or endorsed is handed out only on explicit request (`--allow-unverified`).

Grants that are not valid are ignored, and slots they would back get no new file key.

## Anchor

`<key>.anchors.json` maps an entry key (the vault id, or `<vaultId>/<lineage>` for a restored copy) to
`{ "Version", "OwnerId", "Generation", "JournalHeadHash", "MacBase64", "UpdatedUtc", "PermissionsSigned" }`.
A version-3 MAC is Base64 HMAC-SHA256 under the anchor MAC key of
`v3|<entry key>|<generation>|<journal head>|<owner id>`, followed by `|signed` when
`PermissionsSigned` is set. An entry never moves to an older generation, a fork, or from signed to
unsigned.

## Backups

`<target>/TheVault-Backup/<vaultId>/` holds `store/<xx>/<sha256>` (every file content once, named by
its SHA-256), `journal/<copy>` (a growing copy per journal file) and `sets/<yyyyMMdd-HHmmss>.json` (per
backup: every vault file with its hash and length, and each journal's length). A set is written last.
Backups copy the encrypted files and need no password.
