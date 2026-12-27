using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Spondere.Abstractions.Infrastructure;
using Spondere.Client.Auth;
using Spondere.Client.Services;
using Spondere.Client.Services.Editor;
using Spondere.Client.Services.Config;
using Spondere.Client.Services.Entities;
using Spondere.Client.Services.Bootstrap;
using Spondere.Client.Services.Runs;
using Spondere.Client.Server;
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
    private readonly AuthService _auth;
    private readonly UserDirectoryClient _directory;
    private readonly TemplateShareReport _templateShareReport;
    private readonly ILogger<EntityHub> _logger;

    public EntityHub(
        EntityService entityService,
        RunService runService,
        CrashDraftService crashDraftService,
        ConfigService configService,
        ArchetypeImportService archetypeImportService,
        AuthService auth,
        UserDirectoryClient directory,
        TemplateShareReport templateShareReport,
        ILogger<EntityHub> logger)
    {
        _entityService = entityService;
        _runService = runService;
        _crashDraftService = crashDraftService;
        _configService = configService;
        _archetypeImportService = archetypeImportService;
        _auth = auth;
        _directory = directory;
        _templateShareReport = templateShareReport;
        _logger = logger;
    }

    /// <summary>The caller the current invocation acts for.</summary>
    private ViewerContext Viewer => ViewerContext.From(_auth);

    /// <summary>Resolves the display name for one or more owner ids.</summary>
    /// <param name="ownerIds">The ids to resolve; nulls and duplicates are fine.</param>
    /// <returns>The names that could be resolved. Empty when there is nothing to resolve or the directory fails.</returns>
    private Task<IReadOnlyDictionary<string, string>> OwnerNamesAsync(params string?[] ownerIds)
        => OwnerNameResolution.ResolveAsync(_directory, ownerIds, _logger, Context.ConnectionAborted);

    /// <summary>Resolves the display names for the given owner ids.</summary>
    /// <param name="ownerIds">The ids to resolve; nulls and duplicates are fine.</param>
    private Task<IReadOnlyDictionary<string, string>> OwnerNamesAsync(IEnumerable<string?> ownerIds)
        => OwnerNameResolution.ResolveAsync(_directory, ownerIds, _logger, Context.ConnectionAborted);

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
    public async Task<ArchetypeView?> GetArchetype(string id)
    {
        Archetype? archetype = await _entityService.GetArchetypeAsync(id, Context.ConnectionAborted);
        if (archetype is null)
            return null;
        return ArchetypeViewMapper.From(archetype, Viewer, await OwnerNamesAsync(archetype.OwnerId));
    }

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
    public async Task<ArchetypeView> CreateArchetype(string name)
    {
        Archetype created = await _entityService.CreateArchetypeAsync(
            new Archetype(
                string.Empty,
                name,
                new ArchetypeGraph([], [], string.Empty),
                new ConfigPageLayout([]),
                string.Empty),
            Context.ConnectionAborted);
        return ArchetypeViewMapper.From(created, Viewer, await OwnerNamesAsync(created.OwnerId));
    }

    /// <summary>Saves an archetype from the editor.</summary>
    /// <remarks>The crash draft rotates into the backup set on success, so the browser needs no knowledge of drafts.</remarks>
    public async Task<ArchetypeView> UpdateArchetype(Archetype archetype)
    {
        Archetype updated = await _entityService.UpdateArchetypeAsync(archetype, Context.ConnectionAborted);
        await _configService.PruneStaleProfileKeysAsync(updated.Graph, updated.Id, Context.ConnectionAborted);
        _crashDraftService.RenameToBackup(archetype.Id);
        return ArchetypeViewMapper.From(updated, Viewer, await OwnerNamesAsync(updated.OwnerId));
    }

    /// <summary>Gets an instance.</summary>
    public async Task<InstanceView?> GetInstance(string id)
    {
        Instance? instance = await _entityService.GetInstanceAsync(id, Context.ConnectionAborted);
        if (instance is null)
            return null;
        return InstanceViewMapper.From(instance, Viewer, await OwnerNamesAsync(instance.OwnerId));
    }

    /// <summary>Lists every instance.</summary>
    public async Task<IReadOnlyList<InstanceView>> ListInstances()
    {
        IReadOnlyList<Instance> instances = await _entityService.ListInstancesAsync(Context.ConnectionAborted);
        IReadOnlyDictionary<string, string> names = await OwnerNamesAsync(instances.Select(instance => instance.OwnerId));
        return instances.Select(instance => InstanceViewMapper.From(instance, Viewer, names)).ToList();
    }

    /// <summary>Lists every archetype.</summary>
    public async Task<IReadOnlyList<ArchetypeView>> ListArchetypes()
    {
        IReadOnlyList<Archetype> archetypes = await _entityService.ListArchetypesAsync(Context.ConnectionAborted);
        IReadOnlyDictionary<string, string> names = await OwnerNamesAsync(archetypes.Select(archetype => archetype.OwnerId));
        return archetypes.Select(archetype => ArchetypeViewMapper.From(archetype, Viewer, names)).ToList();
    }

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
    public async Task<InstanceView> CreateInstance(string archetypeRef, Profile profile, string? name)
    {
        Instance created = await _entityService.CreateInstanceAsync(
            new Instance(string.Empty, name, archetypeRef, profile, isPublic: false, description: null, category: null, tags: []),
            Context.ConnectionAborted);
        return InstanceViewMapper.From(created, Viewer, await OwnerNamesAsync(created.OwnerId));
    }

    /// <summary>Renames an instance.</summary>
    public async Task<InstanceView?> RenameInstance(string instanceId, string name)
    {
        Instance? renamed = await _entityService.RenameInstanceAsync(instanceId, name, Context.ConnectionAborted);
        return renamed is null ? null : InstanceViewMapper.From(renamed, Viewer, await OwnerNamesAsync(renamed.OwnerId));
    }

    /// <summary>Sets an instance's description.</summary>
    public async Task<InstanceView?> UpdateInstanceDescription(string instanceId, string? description)
    {
        Instance? updated = await _entityService.UpdateInstanceDescriptionAsync(instanceId, description, Context.ConnectionAborted);
        return updated is null ? null : InstanceViewMapper.From(updated, Viewer, await OwnerNamesAsync(updated.OwnerId));
    }

    /// <summary>Publishes an instance to the shared store.</summary>
    /// <remarks>Refused with the server's message when the instance's profile references client-scope pool entries.</remarks>
    public Task<HubResult<InstanceView>> PublishInstance(string instanceId)
        => HubCalls.TryAsync(async () =>
        {
            Instance published = await _entityService.PublishInstanceAsync(instanceId, Context.ConnectionAborted);
            return InstanceViewMapper.From(published, Viewer, await OwnerNamesAsync(published.OwnerId));
        });

    /// <summary>Publishes an archetype to the shared store.</summary>
    public Task<HubResult<ArchetypeView>> PublishArchetype(string archetypeId)
        => HubCalls.TryAsync(async () =>
        {
            Archetype published = await _entityService.PublishArchetypeAsync(archetypeId, Context.ConnectionAborted);
            return ArchetypeViewMapper.From(published, Viewer, await OwnerNamesAsync(published.OwnerId));
        });

    /// <summary>Copies a shared instance into the caller's private store.</summary>
    /// <param name="instanceId">Id of the shared instance to copy.</param>
    /// <param name="copyArchetype">Whether the referenced archetype is copied as well and the instance points at the copy.</param>
    public Task<HubResult<InstanceView>> CopyInstanceToPrivate(string instanceId, bool copyArchetype)
        => HubCalls.TryAsync(async () =>
        {
            Instance copy = await _entityService.CopyInstanceToPrivateAsync(instanceId, copyArchetype, Context.ConnectionAborted);
            return InstanceViewMapper.From(copy, Viewer, await OwnerNamesAsync(copy.OwnerId));
        });

    /// <summary>Copies a shared archetype into the caller's private store.</summary>
    public Task<HubResult<ArchetypeView>> CopyArchetypeToPrivate(string archetypeId)
        => HubCalls.TryAsync(async () =>
        {
            Archetype copy = await _entityService.CopyArchetypeToPrivateAsync(archetypeId, Context.ConnectionAborted);
            return ArchetypeViewMapper.From(copy, Viewer, await OwnerNamesAsync(copy.OwnerId));
        });

    /// <summary>Archives a shared entity into the shared archive mirror.</summary>
    /// <remarks>Admin-only; the server re-reads the caller's role per request.</remarks>
    public Task<HubResult<bool>> ArchiveShared(SharedEntityKind kind, string id)
        => HubCalls.TryAsync(() => _entityService.ArchiveSharedAsync(kind, id, Context.ConnectionAborted));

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
    public async Task<InstanceView?> AddStreamFolder(string instanceId, string name)
    {
        Instance? updated = await _entityService.AddStreamFolderAsync(instanceId, name, Context.ConnectionAborted);
        return updated is null ? null : InstanceViewMapper.From(updated, Viewer, await OwnerNamesAsync(updated.OwnerId));
    }

    /// <summary>Removes a folder from an instance's registry. Refuses while a stream is filed under it.</summary>
    public async Task<InstanceView?> RemoveStreamFolder(string instanceId, string name)
    {
        Instance? updated = await _entityService.RemoveStreamFolderAsync(instanceId, name, Context.ConnectionAborted);
        return updated is null ? null : InstanceViewMapper.From(updated, Viewer, await OwnerNamesAsync(updated.OwnerId));
    }

    /// <summary>Renames a folder and rewrites every stream filed under it.</summary>
    /// <remarks>The rename is one server-side operation. The calling browser invalidates the roster and the instance; other browsers pick the change up on their next refetch.</remarks>
    public async Task<InstanceView?> RenameStreamFolder(string instanceId, string from, string to)
    {
        Instance? updated = await _entityService.RenameStreamFolderAsync(instanceId, from, to, Context.ConnectionAborted);
        return updated is null ? null : InstanceViewMapper.From(updated, Viewer, await OwnerNamesAsync(updated.OwnerId));
    }

    /// <summary>Returns the template share failures from the last bootstrap run.</summary>
    /// <remarks>Admin-only; an empty list for everyone else and when nothing failed. Browsers that missed the push call this on mount.</remarks>
    public IReadOnlyList<TemplateShareFailure> GetTemplateShareFailures()
        => Viewer.IsAdmin ? _templateShareReport.Current : [];

    /// <summary>Dismisses the pending template share failures.</summary>
    /// <remarks>Admin-only. Clears the report every browser pulls, so a dismissed report stays dismissed.</remarks>
    public void DismissTemplateShareFailures()
    {
        if (Viewer.IsAdmin)
            _templateShareReport.Clear();
    }
}
