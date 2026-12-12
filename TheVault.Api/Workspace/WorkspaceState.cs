using System.Text.Json;

namespace TheVault.Api.Workspace;

/// <summary>
/// What a workspace knows between sync rounds: which vault folder it mirrors into which local folder, and
/// for every entry the state both sides had after the last round (the baseline). A change is detected
/// against the baseline: locally by size, time and content hash, in the vault by revision.
/// Stored as JSON outside the working folder, so tools working in the folder never see it.
/// </summary>
public sealed class WorkspaceState
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;
    public string VaultId { get; set; } = "";
    public string ActorId { get; set; } = "";
    /// <summary>The vault's folder on disk (for display and resuming).</summary>
    public string VaultLocation { get; set; } = "";
    /// <summary>The mirrored folder inside the vault, e.g. <c>/root/project</c>.</summary>
    public string VaultFolder { get; set; } = "/";
    public string LocalPath { get; set; } = "";
    public List<string> Ignore { get; set; } = new();
    /// <summary>Free-form choice of the program that opens the workspace (kept for the GUI).</summary>
    public string? OpenWith { get; set; }
    /// <summary>The user chose to keep the workspace when the app closed (it continues when the vault is
    /// opened again). A workspace left without this mark was left behind by a crash.</summary>
    public bool Kept { get; set; }
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastSyncUtc { get; set; }
    /// <summary>Baseline per relative path (<c>/</c>-separated, as named in the vault).</summary>
    public Dictionary<string, WorkspaceEntry> Entries { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static WorkspaceState Load(string path)
    {
        WorkspaceState state = JsonSerializer.Deserialize<WorkspaceState>(File.ReadAllText(path), Json)
            ?? throw new InvalidDataException("Empty workspace state: " + path);
        if (state.Version != CurrentVersion)
            throw new InvalidDataException($"Unsupported workspace state version {state.Version}: {path}");
        state.Entries = new Dictionary<string, WorkspaceEntry>(state.Entries, StringComparer.OrdinalIgnoreCase);
        return state;
    }

    /// <summary>Writes the state atomically (temp file, then replace), so a crash leaves the old or the new one.</summary>
    public void Save(string path)
    {
        string temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
        File.Move(temp, path, overwrite: true);
    }
}

public sealed class WorkspaceEntry
{
    public bool IsDirectory { get; set; }
    /// <summary>The vault revision at the last round (files); the node revision (folders).</summary>
    public string? Revision { get; set; }
    public long Size { get; set; }
    /// <summary>Local last-write time (UTC ticks) at the last round.</summary>
    public long LastWriteTicks { get; set; }
    /// <summary>SHA-256 (hex) of the local content at the last round.</summary>
    public string? Sha256 { get; set; }
    /// <summary>In the vault, but not in the workspace (no read/list right, or a name Windows cannot use).
    /// Never deleted because it is missing locally.</summary>
    public bool Unavailable { get; set; }
    /// <summary>Readable but not writable: the local copy is read-only.</summary>
    public bool ReadOnly { get; set; }
}
