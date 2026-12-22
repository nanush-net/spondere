using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Spondere.Abstractions.Infrastructure;
using Spondere.Client.Services;
using Spondere.Client.Services.Editor;
using Spondere.Client.Services.Config;
using Spondere.Client.Services.Entities;
using Spondere.Client.Services.Runs;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Graphs;

namespace Spondere.Client.Hubs;

/// <summary>The hub the browser holds for the entity catalog: archetypes, instances, streams, and projects.</summary>
[Authorize]
public sealed class EntityHub : Hub
{
    private readonly EntityService _entityService;
    private readonly RunService _runService;
    private readonly CrashDraftService _crashDraftService;
    private readonly ConfigService _configService;
    private readonly ArchetypeImportService _archetypeImportService;
    private readonly ILogger<EntityHub> _logger;

    public EntityHub(
        EntityService entityService,
        RunService runService,
        CrashDraftService crashDraftService,
        ConfigService configService,
        ArchetypeImportService archetypeImportService,
        ILogger<EntityHub> logger)
    {
        _entityService = entityService;
        _runService = runService;
        _crashDraftService = crashDraftService;
        _configService = configService;
        _archetypeImportService = archetypeImportService;
        _logger = logger;
    }

    /// <summary>Fetches the whole roster in one call.</summary>
    public async Task<RosterDto> GetRoster()
    {
        try
        {
            CancellationToken ct = Context.ConnectionAborted;

            Task<IReadOnlyList<Promoted>> promotedTask = _entityService.ListPromotedAsync(ct);
            Task<IReadOnlyList<EventStream>> streamsTask = _entityService.ListEventStreamsAsync(null, null, ct);

            await Task.WhenAll(promotedTask, streamsTask);

            return new RosterDto(
                await promotedTask,
                await streamsTask);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "GetRoster failed");
            throw;
        }
    }

    /// <summary>Gets an archetype.</summary>
    public Task<Archetype?> GetArchetype(string id)
        => _entityService.GetArchetypeAsync(id, Context.ConnectionAborted);

    /// <summary>Exports an archetype in the storage format.</summary>
    public async Task<ExportArchetypeResult?> ExportArchetype(string archetypeId)
    {
        Archetype? archetype = await _entityService.GetArchetypeAsync(archetypeId, Context.ConnectionAborted);
        if (archetype is null)
            return null;

        string name = archetype.Name ?? "archetype";
        string json = JsonSerializer.Serialize(archetype, SpondereJson.Options);
        return new ExportArchetypeResult(name, json);
    }

    /// <summary>Imports an archetype from a storage-format JSON document.</summary>
    public async Task<ImportArchetypeResult> ImportArchetype(string json)
    {
        ArchetypeImportResult result = await _archetypeImportService.ImportAsync(json, Context.ConnectionAborted);
        return ImportArchetypeResult.From(result);
    }

    /// <summary>Creates an archetype with an empty graph.</summary>
    public Task<Archetype> CreateArchetype(string name)
        => _entityService.CreateArchetypeAsync(
            name,
            new ArchetypeGraph([], [], string.Empty),
            new ConfigPageLayout([]),
            Context.ConnectionAborted);

    /// <summary>Saves an archetype from the editor.</summary>
    /// <remarks>The crash draft rotates into the backup set on success, so the browser needs no knowledge of drafts.</remarks>
    public async Task<Archetype> UpdateArchetype(Archetype archetype)
    {
        Archetype updated = await _entityService.UpdateArchetypeAsync(archetype, Context.ConnectionAborted);
        await _configService.PruneStaleProfileKeysAsync(updated.Graph, updated.Id, Context.ConnectionAborted);
        _crashDraftService.RenameToBackup(archetype.Id);
        return updated;
    }

    /// <summary>Gets an instance.</summary>
    public Task<Instance?> GetInstance(string id)
        => _entityService.GetInstanceAsync(id, Context.ConnectionAborted);

    /// <summary>Lists every instance.</summary>
    public Task<IReadOnlyList<Instance>> ListInstances()
        => _entityService.ListInstancesAsync(Context.ConnectionAborted);

    /// <summary>Lists every archetype.</summary>
    public Task<IReadOnlyList<Archetype>> ListArchetypes()
        => _entityService.ListArchetypesAsync(Context.ConnectionAborted);

    /// <summary>Creates a stream.</summary>
    public Task<EventStream> CreateStream(string name, string instanceRef, string projectRef)
        => _entityService.CreateEventStreamAsync(name, instanceRef, projectRef, Context.ConnectionAborted);

    /// <summary>Lists every project.</summary>
    public Task<IReadOnlyList<Project>> ListProjects()
        => _entityService.ListProjectsAsync(Context.ConnectionAborted);

    /// <summary>Reads a project by id.</summary>
    public Task<Project?> GetProject(string projectId)
        => _entityService.GetProjectAsync(projectId, Context.ConnectionAborted);

    /// <summary>Creates a project.</summary>
    public Task<Project> CreateProject(string name)
        => _entityService.CreateProjectAsync(name, Context.ConnectionAborted);

    /// <summary>Renames a project.</summary>
    public async Task<Project?> RenameProject(string projectId, string name)
    {
        Project? existing = await _entityService.GetProjectAsync(projectId, Context.ConnectionAborted);

        if (existing is null)
            return null;

        Project renamed = new(existing.Id, name);

        return await _entityService.UpdateProjectAsync(renamed, Context.ConnectionAborted);
    }

    /// <summary>Archives a project and everything that depends on it.</summary>
    /// <remarks>A project with a run in flight is refused with the streams named; the server route performs the cascade and does not check runs itself.</remarks>
    public async Task<ArchiveProjectResult> ArchiveProject(string projectId)
    {
        IReadOnlyList<EventStream> streams = await _entityService.ListEventStreamsAsync(
            null, projectId, Context.ConnectionAborted);

        List<string> running = streams
            .Where(stream => _runService.HasActiveRun(stream.Id))
            .Select(stream => stream.Name)
            .ToList();

        if (running.Count > 0)
            return ArchiveProjectResult.Blocked(running);

        bool archived = await _entityService.ArchiveProjectAsync(projectId, Context.ConnectionAborted);
        return archived ? ArchiveProjectResult.Archived() : ArchiveProjectResult.Missing();
    }

    /// <summary>Creates an instance from an archetype and a profile.</summary>
    public Task<Instance> CreateInstance(string archetypeRef, Profile profile, string? name)
        => _entityService.CreateInstanceAsync(name, archetypeRef, profile, null, Context.ConnectionAborted);

    /// <summary>Renames an instance.</summary>
    public Task<Instance?> RenameInstance(string instanceId, string name)
        => _entityService.RenameInstanceAsync(instanceId, name, Context.ConnectionAborted);

    /// <summary>Sets an instance's description.</summary>
    public Task<Instance?> UpdateInstanceDescription(string instanceId, string? description)
        => _entityService.UpdateInstanceDescriptionAsync(instanceId, description, Context.ConnectionAborted);

    /// <summary>Adds an instance to the current user's roster.</summary>
    public Task<Promoted> CreatePromoted(string instanceRef)
        => _entityService.CreatePromotedAsync(instanceRef, Context.ConnectionAborted);

    /// <summary>Removes an instance from the current user's roster.</summary>
    public Task<bool> DeletePromoted(string promotedId)
        => _entityService.DeletePromotedAsync(promotedId, Context.ConnectionAborted);

    /// <summary>Archives an instance.</summary>
    public Task<bool> DeleteInstance(string instanceId)
        => _entityService.DeleteInstanceAsync(instanceId, Context.ConnectionAborted);

    /// <summary>Deletes an archetype.</summary>
    public Task<DeleteArchetypeResult> DeleteArchetype(string archetypeId)
        => _entityService.DeleteArchetypeAsync(archetypeId, Context.ConnectionAborted);

    /// <summary>Renames a stream.</summary>
    public Task<EventStream?> RenameStream(string streamId, string name)
        => _entityService.RenameEventStreamAsync(streamId, name, Context.ConnectionAborted);

    /// <summary>Deletes a stream's metadata entity.</summary>
    public Task<bool> ArchiveStream(string streamId)
        => _entityService.ArchiveEventStreamAsync(streamId, Context.ConnectionAborted);

    /// <summary>Sets a stream's unread flag.</summary>
    public Task<EventStream?> SetStreamUnread(string streamId, bool unread)
        => _entityService.SetStreamUnreadAsync(streamId, unread, Context.ConnectionAborted);

    /// <summary>Files a stream under a folder, or clears its folder.</summary>
    public Task<EventStream?> SetStreamFolder(string streamId, string? folder)
        => _entityService.SetStreamFolderAsync(streamId, folder, Context.ConnectionAborted);

    /// <summary>Adds a folder to an instance's registry.</summary>
    public Task<Instance?> AddStreamFolder(string instanceId, string name)
        => _entityService.AddStreamFolderAsync(instanceId, name, Context.ConnectionAborted);

    /// <summary>Removes a folder from an instance's registry. Refuses while a stream is filed under it.</summary>
    public Task<Instance?> RemoveStreamFolder(string instanceId, string name)
        => _entityService.RemoveStreamFolderAsync(instanceId, name, Context.ConnectionAborted);

    /// <summary>Renames a folder and rewrites every stream filed under it.</summary>
    /// <remarks>The rename is one server-side operation. The calling browser invalidates the roster and the instance; other browsers pick the change up on their next refetch.</remarks>
    public Task<Instance?> RenameStreamFolder(string instanceId, string from, string to)
        => _entityService.RenameStreamFolderAsync(instanceId, from, to, Context.ConnectionAborted);
}
