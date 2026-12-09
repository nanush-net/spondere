using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Graphs;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services.Editor;

/// <summary>Owns an archetype's crash draft and its rotating backup set.</summary>
/// <remarks>
/// A draft is one JSON file per archetype, written atomically. An explicit save rotates the draft into the
/// archetype's backup set, which keeps a fixed number of timestamped files and drops the oldest. The files live
/// on the client, per device.
/// This service owns draft and backup files only; entity storage belongs elsewhere.
/// </remarks>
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

    /// <summary>Saves an archetype's draft.</summary>
    /// <remarks>Stamps the current time and replaces any prior draft, because an archetype holds one draft.</remarks>
    /// <param name="draft">The draft to save.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public async Task SaveDraftAsync(CrashDraft draft, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_draftsDir);
        CrashDraft stamped = draft with { SavedAt = DateTime.UtcNow };
        string json = JsonSerializer.Serialize(stamped, SpondereJson.Options);
        await AtomicWrite.WriteAllTextAsync(DraftPath(draft.ArchetypeId), json, cancellationToken);
        _logger.LogDebug("Saved crash draft for {ArchetypeId}", draft.ArchetypeId);
    }

    /// <summary>Loads an archetype's draft.</summary>
    /// <remarks>A missing draft is an expected outcome: it means nothing is unsaved.</remarks>
    /// <param name="archetypeId">Id of the archetype.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The draft, or null when the archetype has none.</returns>
    public async Task<CrashDraft?> LoadDraftAsync(string archetypeId, CancellationToken cancellationToken)
    {
        string path = DraftPath(archetypeId);
        if (!File.Exists(path))
            return null;

        string json = await File.ReadAllTextAsync(path, cancellationToken);
        return JsonSerializer.Deserialize<CrashDraft>(json, SpondereJson.Options);
    }

    /// <summary>Lists every saved draft.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>One draft per archetype. Empty when none exist. Never null.</returns>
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

    /// <summary>Deletes an archetype's draft.</summary>
    /// <param name="archetypeId">Id of the archetype.</param>
    /// <returns>True when a draft was deleted; false when the archetype had none.</returns>
    public bool DeleteDraft(string archetypeId)
    {
        string path = DraftPath(archetypeId);
        if (!File.Exists(path))
            return false;

        File.Delete(path);
        _logger.LogDebug("Deleted crash draft for {ArchetypeId}", archetypeId);
        return true;
    }

    /// <summary>Rotates an archetype's draft into its backup set.</summary>
    /// <remarks>Does nothing when the archetype has no draft.</remarks>
    /// <param name="archetypeId">Id of the archetype.</param>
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

    /// <summary>Drops the oldest backups until the archetype's backup set is within its cap.</summary>
    /// <remarks>Timestamped filenames sort chronologically, so the oldest files come first.</remarks>
    /// <param name="backupDir">The archetype's backup directory.</param>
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

/// <summary>An unsaved editing document and the hash of its last valid state.</summary>
/// <param name="ArchetypeId">Id of the archetype the draft belongs to.</param>
/// <param name="Name">The archetype's name as edited.</param>
/// <param name="Graph">The graph as edited.</param>
/// <param name="Layout">The config page layout as edited.</param>
/// <param name="LastValidatedHash">Hash of the graph's last valid state, or null.</param>
/// <param name="Projections">Projection ids the archetype uses, or null when it declares none.</param>
/// <param name="ControlTriggerBindings">Control trigger bindings, or null when the archetype binds none.</param>
/// <param name="EntryNodeId">The entry node's trigger node id, or null when the archetype declares none.</param>
/// <param name="Notes">Author-placed canvas notes, or null when the draft predates notes. Optional so old drafts still load.</param>
/// <param name="SavedAt">Time the service stamped the draft on write.</param>
public sealed record CrashDraft(
    string ArchetypeId,
    string Name,
    ArchetypeGraph Graph,
    ConfigPageLayout Layout,
    string? LastValidatedHash,
    IReadOnlyList<string>? Projections,
    ControlTriggerBindings? ControlTriggerBindings,
    string? EntryNodeId,
    DateTime SavedAt,
    IReadOnlyList<ArchetypeNote>? Notes = null);
