using System.Text.Json;
using Microsoft.Extensions.Logging;
using Spondere.Core.Config;
using Spondere.Core.Graphs;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services;

// Crash draft + backup file I/O (D-UI-024). Per-archetype JSON files under
// {draftsDir}/{archetypeId}.json, written atomically (D-ES-018). On an explicit
// save the draft is renamed into a rotating backup set - up to 10 per archetype,
// oldest evicted, timestamped filenames. Per-device, client-side. Separate from
// EntityService: this owns only draft/backup files.
public sealed class CrashDraftService
{
    private const int MaxBackups = 10;

    private readonly string _draftsDir;
    private readonly string _backupsDir;
    private readonly ILogger<CrashDraftService> _logger;

    internal CrashDraftService(string draftsDir, string backupsDir, ILogger<CrashDraftService> logger)
    {
        _draftsDir = draftsDir;
        _backupsDir = backupsDir;
        _logger = logger;
    }

    // Write the draft atomically, stamped with the current time. Overwrites any
    // prior draft for the archetype - one draft per archetype.
    public async Task SaveDraftAsync(CrashDraft draft, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_draftsDir);
        CrashDraft stamped = draft with { SavedAt = DateTime.UtcNow };
        string json = JsonSerializer.Serialize(stamped, SpondereJson.Options);
        await AtomicWrite.WriteAllTextAsync(DraftPath(draft.ArchetypeId), json, cancellationToken);
        _logger.LogDebug("Saved crash draft for {ArchetypeId}", draft.ArchetypeId);
    }

    // Null when no draft exists for the archetype (expected - nothing unsaved).
    public async Task<CrashDraft?> LoadDraftAsync(string archetypeId, CancellationToken cancellationToken)
    {
        string path = DraftPath(archetypeId);
        if (!File.Exists(path))
            return null;

        string json = await File.ReadAllTextAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<CrashDraft>(json, SpondereJson.Options);
    }

    public async Task<IReadOnlyList<CrashDraft>> ListDraftsAsync(CancellationToken cancellationToken)
    {
        if (!Directory.Exists(_draftsDir))
            return [];

        List<CrashDraft> drafts = [];
        foreach (string path in Directory.EnumerateFiles(_draftsDir, "*.json"))
        {
            string json = await File.ReadAllTextAsync(path, cancellationToken);
            CrashDraft? draft = JsonSerializer.Deserialize<CrashDraft>(json, SpondereJson.Options);
            if (draft is not null)
                drafts.Add(draft);
        }
        return drafts;
    }

    // Remove the archetype's draft. False when there was none (expected).
    public bool DeleteDraft(string archetypeId)
    {
        string path = DraftPath(archetypeId);
        if (!File.Exists(path))
            return false;

        File.Delete(path);
        _logger.LogDebug("Deleted crash draft for {ArchetypeId}", archetypeId);
        return true;
    }

    // On explicit save: move the draft into the archetype's backup set, then
    // evict the oldest beyond the cap. A no-op when no draft exists.
    public void RenameToBackup(string archetypeId)
    {
        string draftPath = DraftPath(archetypeId);
        if (!File.Exists(draftPath))
            return;

        string backupDir = Path.Combine(_backupsDir, archetypeId);
        Directory.CreateDirectory(backupDir);

        string timestamp = DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff");
        File.Move(draftPath, Path.Combine(backupDir, $"{timestamp}.json"), overwrite: true);
        EvictOldBackups(backupDir);

        _logger.LogInformation("Rotated crash draft to backup for {ArchetypeId}", archetypeId);
    }

    // Timestamp filenames sort lexically = chronologically; drop the oldest
    // until the cap holds.
    private static void EvictOldBackups(string backupDir)
    {
        List<string> backups = Directory
            .EnumerateFiles(backupDir, "*.json")
            .OrderBy(Path.GetFileName, StringComparer.Ordinal)
            .ToList();

        for (int i = 0; i < backups.Count - MaxBackups; i++)
            File.Delete(backups[i]);
    }

    private string DraftPath(string archetypeId) => Path.Combine(_draftsDir, $"{archetypeId}.json");
}

// The draft's content: the editing document plus the last-validated hash
// (D-UI-024). SavedAt is stamped by the service on write.
public sealed record CrashDraft(
    string ArchetypeId,
    string Name,
    ArchetypeGraph Graph,
    ConfigPageLayout Layout,
    string? LastValidatedHash,
    DateTime SavedAt);
