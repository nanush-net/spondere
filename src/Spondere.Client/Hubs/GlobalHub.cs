using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Spondere.Abstractions;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Projections;
using Spondere.Abstractions.Types;
using Spondere.Client.Auth;
using Spondere.Client.FileSystem;
using Spondere.Client.Policy;
using Spondere.Client.Projections;
using Spondere.Client.Services;
using Spondere.Config;
using Spondere.Core.Config;
using Spondere.Core.Content;
using Spondere.Core.Entities;
using Spondere.Core.Events;
using Spondere.Core.Graphs;
using Spondere.Engine.Registries;
using Spondere.Engine.Validation;

namespace Spondere.Client.Hubs;

/// <summary>The hub the browser holds for the whole session.</summary>
/// <remarks>
/// The scope is global: roster updates, instance changes, pool management, and connection status reach one
/// connection per browser, which lives for the session. The hub is a thin pass-through to the client services
/// and manages no groups of its own. Pool entry mutations return the affected entry; the UI invalidates its
/// query cache.
/// </remarks>
[Authorize]
public sealed class GlobalHub : Hub
{
    private readonly EntityService _entityService;
    private readonly RunService _runService;
    private readonly ConfigService _configService;
    private readonly CrashDraftService _crashDraftService;
    private readonly EditorLayoutService _editorLayoutService;
    private readonly PoolService _poolService;
    private readonly SecretService _secrets;
    private readonly FileSystemBrowser _fileSystemBrowser;
    private readonly IPathPicker _pathPicker;
    private readonly PathPolicyStore _pathPolicyStore;
    private readonly KnowledgeBaseBindingService _knowledgeBaseBindingService;
    private readonly Func<Guid?> _userIdProvider;
    private readonly IInferenceAdapterRegistry _adapterRegistry;
    private readonly NodeRegistry _nodeRegistry;
    private readonly TypeRegistry _typeRegistry;
    private readonly ProjectionDefinitionRegistry _projectionDefinitionRegistry;
    private readonly ILogger<GlobalHub> _logger;

    public GlobalHub(
        EntityService entityService,
        RunService runService,
        ConfigService configService,
        CrashDraftService crashDraftService,
        EditorLayoutService editorLayoutService,
        PoolService poolService,
        SecretService secrets,
        FileSystemBrowser fileSystemBrowser,
        IPathPicker pathPicker,
        PathPolicyStore pathPolicyStore,
        KnowledgeBaseBindingService knowledgeBaseBindingService,
        Func<Guid?> userIdProvider,
        IInferenceAdapterRegistry adapterRegistry,
        NodeRegistry nodeRegistry,
        TypeRegistry typeRegistry,
        ProjectionDefinitionRegistry projectionDefinitionRegistry,
        ILogger<GlobalHub> logger)
    {
        _entityService = entityService;
        _runService = runService;
        _configService = configService;
        _crashDraftService = crashDraftService;
        _editorLayoutService = editorLayoutService;
        _poolService = poolService;
        _secrets = secrets;
        _fileSystemBrowser = fileSystemBrowser;
        _pathPicker = pathPicker;
        _pathPolicyStore = pathPolicyStore;
        _knowledgeBaseBindingService = knowledgeBaseBindingService;
        _userIdProvider = userIdProvider;
        _adapterRegistry = adapterRegistry;
        _nodeRegistry = nodeRegistry;
        _typeRegistry = typeRegistry;
        _projectionDefinitionRegistry = projectionDefinitionRegistry;
        _logger = logger;
    }

    /// <summary>Gets the latest run status per stream.</summary>
    /// <remarks>The browser seeds its status map from this on connect, so a refresh reflects the runs already in flight. The scope is global, so this lives on the roster hub rather than the per-stream hub.</remarks>
    /// <returns>The status per stream id. Empty when no run has reported a status.</returns>
    public Task<IReadOnlyDictionary<string, string>> GetStreamStatuses()
        => Task.FromResult(_runService.GetStreamStatuses());

    /// <summary>Gets the streams that have a runtime.</summary>
    /// <remarks>The browser seeds its runtime indicators from this on connect, so a refresh shows which streams are live.</remarks>
    /// <returns>The ids of the streams with a runtime. Empty when none do. Never null.</returns>
    public Task<IReadOnlyList<string>> GetRuntimeStreams()
        => Task.FromResult(_runService.GetRuntimeStreamIds());

    /// <summary>Creates a stream's runtime.</summary>
    /// <remarks>The UI's explicit lifecycle action. A trigger firing creates the runtime through the same path.</remarks>
    /// <param name="streamId">Id of the stream whose runtime is created.</param>
    /// <returns>The outcome. Never null.</returns>
    public Task<BuildRuntimeResult> CreateRuntime(string streamId)
        => _runService.CreateRuntimeAsync(streamId, Context.ConnectionAborted);

    /// <summary>Releases a stream's runtime.</summary>
    /// <remarks>
    /// The UI's explicit lifecycle action. Releasing a runtime whose run is in flight abandons that run, so the
    /// browser asks the user before calling this.
    /// </remarks>
    /// <param name="streamId">Id of the stream whose runtime is released.</param>
    /// <returns>The outcome. Never null.</returns>
    public Task<BuildRuntimeResult> DisposeRuntime(string streamId)
        => _runService.DisposeRuntimeAsync(streamId, Context.ConnectionAborted);

    /// <summary>Reports whether a stream's runtime has a run in flight.</summary>
    /// <remarks>The browser asks before releasing a runtime, so it can warn that the run would be abandoned.</remarks>
    /// <param name="streamId">Id of the stream.</param>
    /// <returns>True when a run is in flight; false otherwise.</returns>
    public Task<bool> HasActiveRun(string streamId)
        => Task.FromResult(_runService.HasActiveRun(streamId));

    /// <summary>Fetches the whole roster in one call.</summary>
    /// <remarks>Cancellation comes from the connection, because SignalR does not inject a token into a client-invoked method.</remarks>
    /// <returns>The promoted entries and the streams. Never null.</returns>
    /// <exception cref="Exception">A store read failed. The failure is logged and rethrown.</exception>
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
    /// <param name="id">Id of the archetype to read.</param>
    /// <returns>The archetype, or null when it does not exist.</returns>
    public Task<Archetype?> GetArchetype(string id)
        => _entityService.GetArchetypeAsync(id, Context.ConnectionAborted);

    /// <summary>Creates an archetype with an empty graph.</summary>
    /// <remarks>The client process mints the id, and the browser opens the editor with the returned entity's id.</remarks>
    /// <param name="name">The archetype's name.</param>
    /// <returns>The created archetype. Never null.</returns>
    public Task<Archetype> CreateArchetype(string name)
        => _entityService.CreateArchetypeAsync(
            name,
            new ArchetypeGraph([], [], string.Empty),
            new ConfigPageLayout([]),
            Context.ConnectionAborted);

    /// <summary>Saves an archetype from the editor.</summary>
    /// <remarks>
    /// The browser sends the whole entity with a stale validation hash, which the load-time hash check catches.
    /// On success the hub rotates the crash draft into the backup set, so the browser needs no knowledge of
    /// drafts.
    /// </remarks>
    /// <param name="archetype">The archetype to save.</param>
    /// <returns>The saved archetype. Never null.</returns>
    public async Task<Archetype> UpdateArchetype(Archetype archetype)
    {
        Archetype updated = await _entityService.UpdateArchetypeAsync(archetype, Context.ConnectionAborted);
        _crashDraftService.RenameToBackup(archetype.Id);
        return updated;
    }

    /// <summary>Validates an archetype in full.</summary>
    /// <remarks>
    /// The engine's validator stays internal; the hub maps its outcome onto the wire types. A passing result
    /// carries the graph's validation hash.
    /// The archetype is validated whole rather than as a bare graph, because its projections and control trigger
    /// bindings take part in validation and in the hash. The control descriptors the binding checks read come from
    /// the projection registry, which lives here in the client process.
    /// </remarks>
    /// <param name="archetype">The archetype to validate.</param>
    /// <returns>The validation result, carrying the hash on a pass and the issues on a failure. Never null.</returns>
    public Task<ValidationResultDto> ValidateGraph(Archetype archetype)
    {
        ValidationOutcome outcome = GraphValidator.Validate(
            archetype.Graph.Nodes,
            archetype.Graph.Edges,
            _nodeRegistry,
            _typeRegistry,
            archetype.Graph.Variables,
            archetype.Projections,
            archetype.ControlTriggerBindings,
            _projectionDefinitionRegistry.GetControlsByProjectionId());

        if (outcome.Graph is not null)
            return Task.FromResult(new ValidationResultDto(true, outcome.Graph.GraphHash, [], outcome.Graph.BackEdgeKeys));

        IReadOnlyList<ValidationIssueDto> issues = outcome.Report!.Issues
            .Select(ToValidationIssueDto)
            .ToList();
        return Task.FromResult(new ValidationResultDto(false, string.Empty, issues, []));
    }

    /// <summary>Runs one validation check against an archetype.</summary>
    /// <remarks>
    /// The browser calls this in real time while the archetype is edited. The archetype is checked whole: its
    /// projections and control trigger bindings take part in the checks and in the hash.
    /// </remarks>
    /// <param name="checkName">Name of the check to run.</param>
    /// <param name="archetype">The archetype to check.</param>
    /// <returns>The first issue the check found, or null when the archetype passes it.</returns>
    /// <exception cref="ArgumentException"><paramref name="checkName"/> names no check.</exception>
    public Task<ValidationIssueDto?> RunCheck(string checkName, Archetype archetype)
    {
        ValidationIssue? issue = GraphValidator.RunCheck(
            checkName,
            archetype.Graph.Nodes,
            archetype.Graph.Edges,
            _nodeRegistry,
            _typeRegistry,
            archetype.Graph.Variables,
            archetype.Projections,
            archetype.ControlTriggerBindings,
            _projectionDefinitionRegistry.GetControlsByProjectionId());

        return Task.FromResult(issue is null ? null : ToValidationIssueDto(issue));
    }

    private static ValidationIssueDto ToValidationIssueDto(ValidationIssue issue) =>
        new(issue.Check, issue.Key, issue.Problem, issue.Resolution);

    /// <summary>Saves a crash draft for an archetype.</summary>
    /// <remarks>The scope is global; the draft belongs to the archetype, not to a stream.</remarks>
    /// <param name="draft">The draft to save.</param>
    /// <returns>A task that completes when the draft is saved.</returns>
    public Task SaveCrashDraft(DraftPayloadDto draft)
        => _crashDraftService.SaveDraftAsync(
            new CrashDraft(
                draft.ArchetypeId,
                draft.Name,
                draft.Graph,
                draft.Layout,
                draft.LastValidatedHash,
                draft.Projections,
                draft.ControlTriggerBindings,
                DateTime.UtcNow),
            Context.ConnectionAborted);

    /// <summary>Loads an archetype's crash draft.</summary>
    /// <param name="archetypeId">Id of the archetype.</param>
    /// <returns>The draft's payload, or null when the archetype has no draft.</returns>
    public async Task<DraftPayloadDto?> LoadCrashDraft(string archetypeId)
    {
        CrashDraft? draft = await _crashDraftService.LoadDraftAsync(archetypeId, Context.ConnectionAborted);
        return draft is null
            ? null
            : new DraftPayloadDto(
                draft.ArchetypeId,
                draft.Name,
                draft.Graph,
                draft.Layout,
                draft.LastValidatedHash,
                draft.Projections,
                draft.ControlTriggerBindings);
    }

    /// <summary>Lists the saved crash drafts.</summary>
    /// <returns>One entry per draft. Empty when none exist. Never null.</returns>
    public async Task<IReadOnlyList<DraftEntryDto>> ListCrashDrafts()
    {
        IReadOnlyList<CrashDraft> drafts = await _crashDraftService.ListDraftsAsync(Context.ConnectionAborted);
        return drafts
            .Select(d => new DraftEntryDto(d.ArchetypeId, d.Name, d.SavedAt))
            .ToList();
    }

    /// <summary>Deletes an archetype's crash draft.</summary>
    /// <param name="archetypeId">Id of the archetype.</param>
    /// <returns>True when a draft was deleted; false when the archetype had none.</returns>
    public Task<bool> DeleteCrashDraft(string archetypeId)
        => Task.FromResult(_crashDraftService.DeleteDraft(archetypeId));

    /// <summary>Gets this device's saved editor layout.</summary>
    /// <remarks>
    /// The scope is global: the layout belongs to the editor, not to a stream. The browser builds its model from
    /// this before the first render. A layout that does not parse is answered with null, so the browser opens on
    /// its factory layout rather than failing to start.
    /// </remarks>
    /// <returns>The saved layout, or null when there is none or it does not parse.</returns>
    /// <exception cref="Exception">The layout file could not be read. The failure is logged and rethrown.</exception>
    public async Task<EditorLayoutDto?> GetEditorLayout()
    {
        try
        {
            EditorLayoutFile? layout = await _editorLayoutService.LoadAsync(Context.ConnectionAborted);
            return layout is null ? null : new EditorLayoutDto(layout.OuterLayout);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "GetEditorLayout failed");
            throw;
        }
    }

    /// <summary>Saves this device's editor layout.</summary>
    /// <param name="outerLayout">The outer FlexLayout model, serialized as a string.</param>
    /// <returns>A task that completes when the layout is saved.</returns>
    public Task SaveEditorLayout(string outerLayout)
        => _editorLayoutService.SaveAsync(
            new EditorLayoutFile(outerLayout),
            Context.ConnectionAborted);

    /// <summary>Gets every registered node type's descriptor.</summary>
    /// <remarks>Feeds the canvas palette, drag-time connection validation, and the node inspector's value rows.</remarks>
    /// <returns>The descriptors. Empty when no node is registered. Never null.</returns>
    public Task<NodeDescriptorListDto> GetNodeDescriptors()
    {
        IReadOnlyList<NodeDescriptorDto> descriptors = _nodeRegistry
            .GetAllWithTypeNames()
            .Select(d => new NodeDescriptorDto(
                d.NodeType,
                d.Descriptor.Category,
                d.Descriptor.Description,
                d.Descriptor.InputPorts.Select(ToPortDto).ToList(),
                d.Descriptor.OutputPorts.Select(ToPortDto).ToList(),
                (d.Descriptor.ValueFields ?? []).Select(ToValueFieldDto).ToList(),
                ToDefaultsDto(_nodeRegistry.ResolveDefaults(d.NodeType)),
                d.Descriptor.IsTrigger))
            .ToList();

        return Task.FromResult(new NodeDescriptorListDto(descriptors));
    }

    /// <summary>Gets every registered projection with the controls it declares.</summary>
    /// <remarks>Feeds the editor's projection association and its per-control trigger node binding.</remarks>
    /// <returns>The projections. Empty when none is registered. Never null.</returns>
    public Task<IReadOnlyList<ProjectionDto>> GetProjections()
    {
        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>> controlsByProjectionId =
            _projectionDefinitionRegistry.GetControlsByProjectionId();
        IReadOnlyDictionary<string, string> displayNamesByProjectionId =
            _projectionDefinitionRegistry.GetDisplayNamesByProjectionId();

        List<ProjectionDto> projections = controlsByProjectionId
            .Select(entry => new ProjectionDto(
                entry.Key,
                displayNamesByProjectionId.GetValueOrDefault(entry.Key, entry.Key),
                entry.Value
                    .Select(c => new ProjectionControlDto(c.Id, c.Kind, c.PayloadTypeName))
                    .ToList()))
            .OrderBy(projection => projection.Id, StringComparer.Ordinal)
            .ToList();

        return Task.FromResult<IReadOnlyList<ProjectionDto>>(projections);
    }

    /// <summary>Maps a value field descriptor onto its wire type.</summary>
    /// <remarks>The type definition is resolved from the registry and is null when the field's type is not registered. The default becomes JSON here, because the inspector reads JSON.</remarks>
    /// <param name="field">The value field to map.</param>
    /// <returns>The wire type. Never null.</returns>
    private ValueFieldDto ToValueFieldDto(ValueFieldDescriptor field)
    {
        TypeDefinitionDto? typeDefinition = null;
        if (_typeRegistry.HasDefinition(field.TypeName))
            typeDefinition = ConfigService.ToTypeDefinitionDto(_typeRegistry.ResolveDefinition(field.TypeName));

        return new ValueFieldDto(
            field.Name,
            field.TypeName,
            typeDefinition,
            field.Default is null ? null : JsonSerializer.SerializeToElement(field.Default));
    }

    /// <summary>Maps a node type's declared defaults onto the wire.</summary>
    /// <remarks>A node default is a CLR object; it becomes JSON at this boundary, the same way the config surface carries it.</remarks>
    /// <param name="defaults">The node type's declared defaults, or null when it declares none.</param>
    /// <returns>The defaults as JSON, keyed by input name. Empty when the node declares none. Never null.</returns>
    private static IReadOnlyDictionary<string, JsonElement> ToDefaultsDto(NodeDefaults? defaults) =>
        defaults is null
            ? new Dictionary<string, JsonElement>()
            : defaults.Values.ToDictionary(
                kvp => kvp.Key,
                kvp => JsonSerializer.SerializeToElement(kvp.Value));

    /// <summary>Maps a port descriptor onto its wire type.</summary>
    /// <remarks>Enum values become strings, so the browser reads them directly. The type definition is resolved from the registry and is null when the port's type is not registered.</remarks>
    /// <param name="p">The descriptor to map.</param>
    /// <returns>The wire type. Never null.</returns>
    private PortDescriptorDto ToPortDto(PortDescriptor p)
    {
        TypeDefinitionDto? typeDefinition = null;
        if (_typeRegistry.HasDefinition(p.TypeName))
            typeDefinition = ConfigService.ToTypeDefinitionDto(_typeRegistry.ResolveDefinition(p.TypeName));

        return new PortDescriptorDto(
            p.Name,
            p.TypeName,
            p.Direction.ToString(),
            p.Convergence.ToString(),
            p.Required,
            typeDefinition,
            p.Tooltip);
    }

    /// <summary>Gets an instance.</summary>
    /// <param name="id">Id of the instance to read.</param>
    /// <returns>The instance, or null when it does not exist.</returns>
    public Task<Instance?> GetInstance(string id)
        => _entityService.GetInstanceAsync(id, Context.ConnectionAborted);

    /// <summary>Lists every instance.</summary>
    /// <returns>The instances. Empty when none exist. Never null.</returns>
    public Task<IReadOnlyList<Instance>> ListInstances()
        => _entityService.ListInstancesAsync(Context.ConnectionAborted);

    /// <summary>Lists every archetype.</summary>
    /// <returns>The archetypes. Empty when none exist. Never null.</returns>
    public Task<IReadOnlyList<Archetype>> ListArchetypes()
        => _entityService.ListArchetypesAsync(Context.ConnectionAborted);

    /// <summary>Creates a stream.</summary>
    /// <param name="name">The stream's display name.</param>
    /// <param name="instanceRef">Id of the instance the stream relates to.</param>
    /// <param name="projectRef">Id of the project the stream belongs to.</param>
    /// <returns>The created stream. Never null.</returns>
    public Task<EventStream> CreateStream(string name, string instanceRef, string projectRef)
        => _entityService.CreateEventStreamAsync(name, instanceRef, projectRef, Context.ConnectionAborted);

    /// <summary>Lists every project.</summary>
    /// <remarks>The roster's new-stream action needs the project list to offer as a selection.</remarks>
    /// <returns>The projects. Empty when none exist. Never null.</returns>
    public Task<IReadOnlyList<Project>> ListProjects()
        => _entityService.ListProjectsAsync(Context.ConnectionAborted);

    /// <summary>Lists a directory on this machine, by name and kind.</summary>
    /// <remarks>
    /// This is the data source for the in-browser picker. It is read-only and returns no file content, because it
    /// lists locations for selection. No policy is consulted, because browsing at config time is the user acting as
    /// the user.
    /// </remarks>
    /// <param name="path">Directory to list. An empty string lists the user's home directory.</param>
    /// <returns>The listing, carrying the listed path, its parent, and its entries. Never null.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is not an absolute canonical path.</exception>
    /// <exception cref="DirectoryNotFoundException"><paramref name="path"/> names no directory.</exception>
    public Task<DirectoryListing> BrowseClientDirectory(string path)
        => Task.FromResult(_fileSystemBrowser.ListDirectory(
            path.Length > 0 ? path : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));

    /// <summary>Asks this machine for a folder, using the operating system's own dialog.</summary>
    /// <remarks>
    /// This is the native counterpart to <see cref="BrowseClientDirectory"/>. Only the machine's own dialog produces
    /// the absolute path the gate canonicalizes and enforces.
    /// <para>
    /// A browser running on another machine is answered with <see cref="PathPickStatus.Unavailable"/> and the dialog
    /// is not shown, because the dialog belongs to this machine's desktop. The caller then falls back to the
    /// in-browser picker, which is drawn where the user is.
    /// </para>
    /// </remarks>
    /// <param name="title">The dialog's caption.</param>
    /// <param name="startPath">The folder the dialog opens at, or an empty string to let the platform choose.</param>
    /// <returns>The outcome. Never null.</returns>
    public Task<PathPickResult> PickClientFolder(string title, string startPath)
    {
        if (!IsLocalBrowser())
        {
            return Task.FromResult(PathPickResult.Unavailable(
                "The browser is not on this machine, so its folder dialog is not where you are looking."));
        }

        PathPickRequest request = new(
            title,
            string.IsNullOrWhiteSpace(startPath) ? null : startPath);

        return _pathPicker.PickAsync(request, Context.ConnectionAborted);
    }

    /// <summary>Reports whether the calling browser is on the machine this process runs on.</summary>
    /// <remarks>
    /// The dialog belongs to this machine, so the question only makes sense for a browser running on it. Any address
    /// that cannot be shown to be loopback is treated as remote, because a wrong guess would put the dialog on the
    /// wrong screen.
    /// </remarks>
    /// <returns>True when the caller reached this hub over a loopback address.</returns>
    private bool IsLocalBrowser()
    {
        string? address = Context.GetHttpContext()?.Connection.RemoteIpAddress?.ToString();

        if (address is null)
            return false;

        return System.Net.IPAddress.TryParse(address, out System.Net.IPAddress? parsed)
            && System.Net.IPAddress.IsLoopback(parsed);
    }

    /// <summary>Reads a project by id.</summary>
    /// <param name="projectId">Id of the project to read.</param>
    /// <returns>The project, or null when it does not exist.</returns>
    public Task<Project?> GetProject(string projectId)
        => _entityService.GetProjectAsync(projectId, Context.ConnectionAborted);

    /// <summary>Creates a project with no directives, no blackboard, and no knowledge base slots.</summary>
    /// <remarks>The one-click create the projects pane uses; every other field is edited on the detail surface.</remarks>
    /// <param name="name">The project's display name.</param>
    /// <returns>The created project. Never null.</returns>
    public Task<Project> CreateProject(string name)
        => _entityService.CreateProjectAsync(name, [], string.Empty, [], Context.ConnectionAborted);

    /// <summary>Renames a project, preserving every other field.</summary>
    /// <param name="projectId">Id of the project to rename.</param>
    /// <param name="name">The new display name.</param>
    /// <returns>The renamed project, or null when it does not exist.</returns>
    public async Task<Project?> RenameProject(string projectId, string name)
    {
        Project? existing = await _entityService.GetProjectAsync(projectId, Context.ConnectionAborted);

        if (existing is null)
            return null;

        Project renamed = new(
            existing.Id, name, existing.Directives, existing.BlackboardPath, existing.KnowledgeBaseSlots);

        return await _entityService.UpdateProjectAsync(renamed, Context.ConnectionAborted);
    }

    /// <summary>Replaces a project's directives, preserving every other field.</summary>
    /// <param name="projectId">Id of the project to update.</param>
    /// <param name="directives">The directives to store.</param>
    /// <returns>The updated project, or null when it does not exist.</returns>
    public Task<Project?> UpdateProjectDirectives(string projectId, IReadOnlyList<Directive> directives)
        => UpdateProjectAsync(projectId, project => new Project(
            project.Id, project.Name, directives, project.BlackboardPath, project.KnowledgeBaseSlots));

    /// <summary>Sets a project's blackboard path, preserving every other field.</summary>
    /// <param name="projectId">Id of the project to update.</param>
    /// <param name="blackboardPath">Path of the blackboard file, or an empty string to clear it.</param>
    /// <returns>The updated project, or null when it does not exist.</returns>
    public Task<Project?> UpdateProjectBlackboardPath(string projectId, string blackboardPath)
        => UpdateProjectAsync(projectId, project => new Project(
            project.Id, project.Name, project.Directives, blackboardPath, project.KnowledgeBaseSlots));

    /// <summary>Reads a project's filesystem rules from the policy folder.</summary>
    /// <param name="projectId">Id of the project whose rules are read.</param>
    /// <returns>The rules. Empty when the project has none. Never null.</returns>
    /// <exception cref="InvalidOperationException">No user is signed in.</exception>
    public Task<IReadOnlyList<PathRule>> GetPathRules(string projectId)
        => _pathPolicyStore.ReadRulesAsync(RequireUserId(), projectId, Context.ConnectionAborted);

    /// <summary>Replaces a project's filesystem rules as one atomic write.</summary>
    /// <remarks>The only rule write path: the policy folder's single entry point is what a future signing scheme gates.</remarks>
    /// <param name="projectId">Id of the project whose rules are replaced.</param>
    /// <param name="rules">The rules to store.</param>
    /// <returns>A task that completes when the rules are written.</returns>
    /// <exception cref="InvalidOperationException">No user is signed in.</exception>
    public Task WritePathRules(string projectId, IReadOnlyList<PathRule> rules)
        => _pathPolicyStore.WriteRulesAsync(RequireUserId(), projectId, rules, Context.ConnectionAborted);

    /// <summary>Adds one location to a knowledge base slot.</summary>
    /// <remarks>The binding is the slot's own record of what it reads. It creates no filesystem access rule.</remarks>
    /// <param name="projectId">Id of the project holding the slot.</param>
    /// <param name="slotName">Name of the slot to bind the location to.</param>
    /// <param name="scope">The component the location resolves on.</param>
    /// <param name="path">The location to bind.</param>
    /// <param name="mode">Whether the location is included in the slot's content or excluded from it.</param>
    /// <param name="includeSubfolders">Whether the binding covers everything under the location.</param>
    /// <returns>The outcome. Never null.</returns>
    public Task<KnowledgeBaseBindResult> AddKnowledgeBaseBinding(
        string projectId,
        string slotName,
        ComponentScope scope,
        string path,
        KnowledgeBaseBindingMode mode,
        bool includeSubfolders)
        => _knowledgeBaseBindingService.AddKnowledgeBaseBindingAsync(
            projectId, slotName, scope, path, mode, includeSubfolders, Context.ConnectionAborted);

    /// <summary>Removes one binding from a knowledge base slot.</summary>
    /// <param name="projectId">Id of the project holding the slot.</param>
    /// <param name="slotName">Name of the slot holding the binding.</param>
    /// <param name="scope">The component the location resolves on.</param>
    /// <param name="path">The bound location to remove.</param>
    /// <returns>The outcome. Never null.</returns>
    public Task<KnowledgeBaseBindResult> RemoveKnowledgeBaseBinding(
        string projectId,
        string slotName,
        ComponentScope scope,
        string path)
        => _knowledgeBaseBindingService.RemoveKnowledgeBaseBindingAsync(
            projectId, slotName, scope, path, Context.ConnectionAborted);

    /// <summary>Replaces one knowledge base binding's location, mode, and coverage.</summary>
    /// <remarks>Passing the binding's current location as the new one changes only its mode and coverage.</remarks>
    /// <param name="projectId">Id of the project holding the slot.</param>
    /// <param name="slotName">Name of the slot holding the binding.</param>
    /// <param name="scope">The component the current location resolves on.</param>
    /// <param name="path">The bound location to replace.</param>
    /// <param name="newPath">The location to bind in its place.</param>
    /// <param name="mode">Whether the replacement is included in the slot's content or excluded from it.</param>
    /// <param name="includeSubfolders">Whether the replacement covers everything under the new location.</param>
    /// <returns>The outcome. Never null.</returns>
    public Task<KnowledgeBaseBindResult> ReplaceKnowledgeBaseBinding(
        string projectId,
        string slotName,
        ComponentScope scope,
        string path,
        string newPath,
        KnowledgeBaseBindingMode mode,
        bool includeSubfolders)
        => _knowledgeBaseBindingService.ReplaceKnowledgeBaseBindingAsync(
            projectId, slotName, scope, path, newPath, mode, includeSubfolders, Context.ConnectionAborted);

    /// <summary>Adds an unbound knowledge base slot to a project.</summary>
    /// <remarks>A slot names a role; the bind flow points it at a location on the user's machine afterwards.</remarks>
    /// <param name="projectId">Id of the project the slot joins.</param>
    /// <param name="slotName">Name of the slot to add.</param>
    /// <returns>The outcome. Never null.</returns>
    public Task<KnowledgeBaseBindResult> AddKnowledgeBaseSlot(string projectId, string slotName)
        => _knowledgeBaseBindingService.AddKnowledgeBaseSlotAsync(
            projectId, slotName, Context.ConnectionAborted);

    /// <summary>Renames a knowledge base slot, leaving its bindings in place.</summary>
    /// <param name="projectId">Id of the project holding the slot.</param>
    /// <param name="slotName">Current name of the slot.</param>
    /// <param name="newName">The name to give the slot.</param>
    /// <returns>The outcome. Never null.</returns>
    public Task<KnowledgeBaseBindResult> RenameKnowledgeBaseSlot(string projectId, string slotName, string newName)
        => _knowledgeBaseBindingService.RenameKnowledgeBaseSlotAsync(
            projectId, slotName, newName, Context.ConnectionAborted);

    /// <summary>Removes a knowledge base slot from a project, bindings and all.</summary>
    /// <param name="projectId">Id of the project holding the slot.</param>
    /// <param name="slotName">Name of the slot to remove.</param>
    /// <returns>The outcome. Never null.</returns>
    public Task<KnowledgeBaseBindResult> RemoveKnowledgeBaseSlot(string projectId, string slotName)
        => _knowledgeBaseBindingService.RemoveKnowledgeBaseSlotAsync(
            projectId, slotName, Context.ConnectionAborted);

    /// <summary>Archives a project and everything that depends on it.</summary>
    /// <remarks>
    /// The active-run check happens here, in the client process, before the server is asked: a project with a
    /// run in flight is refused with the streams named, so the browser can tell the user to stop them first. The
    /// server route is user-scoped and performs the cascade; it does not check runs itself.
    /// </remarks>
    /// <param name="projectId">Id of the project to archive.</param>
    /// <returns>The outcome. Never null.</returns>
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

    /// <summary>Reads the signed-in user's id, which keys the policy folder.</summary>
    /// <returns>The user id as text. Never null.</returns>
    /// <exception cref="InvalidOperationException">No user is signed in.</exception>
    private string RequireUserId()
        => _userIdProvider()?.ToString()
            ?? throw new InvalidOperationException("A project operation needs a signed-in user.");

    /// <summary>Read-modify-writes a project through the one mutation path.</summary>
    /// <param name="projectId">Id of the project to update.</param>
    /// <param name="rebuild">Builds the replacement from the stored project.</param>
    /// <returns>The updated project, or null when it does not exist.</returns>
    private async Task<Project?> UpdateProjectAsync(string projectId, Func<Project, Project> rebuild)
    {
        Project? existing = await _entityService.GetProjectAsync(projectId, Context.ConnectionAborted);

        if (existing is null)
            return null;

        return await _entityService.UpdateProjectAsync(rebuild(existing), Context.ConnectionAborted);
    }

    /// <summary>Creates an instance from an archetype and a profile.</summary>
    /// <param name="archetypeRef">Id of the archetype to build from.</param>
    /// <param name="profile">The profile holding the instance's config values.</param>
    /// <param name="name">The instance's name, or null.</param>
    /// <returns>The created instance. Never null.</returns>
    public Task<Instance> CreateInstance(string archetypeRef, Profile profile, string? name)
        => _entityService.CreateInstanceAsync(name, archetypeRef, profile, null, Context.ConnectionAborted);

    /// <summary>Renames an instance.</summary>
    /// <param name="instanceId">Id of the instance to rename.</param>
    /// <param name="name">The new name.</param>
    /// <returns>The renamed instance, or null when it does not exist.</returns>
    public Task<Instance?> RenameInstance(string instanceId, string name)
        => _entityService.RenameInstanceAsync(instanceId, name, Context.ConnectionAborted);

    /// <summary>Sets an instance's description.</summary>
    /// <remarks>Read-modify-writes the description, preserving every other field.</remarks>
    /// <param name="instanceId">Id of the instance to update.</param>
    /// <param name="description">The new description, or null to clear it.</param>
    /// <returns>The updated instance, or null when it does not exist.</returns>
    public Task<Instance?> UpdateInstanceDescription(string instanceId, string? description)
        => _entityService.UpdateInstanceDescriptionAsync(instanceId, description, Context.ConnectionAborted);

    /// <summary>Adds an instance to the current user's roster.</summary>
    /// <param name="instanceRef">Id of the instance to add.</param>
    /// <returns>The created promotion record. Never null.</returns>
    public Task<Promoted> CreatePromoted(string instanceRef)
        => _entityService.CreatePromotedAsync(instanceRef, Context.ConnectionAborted);

    /// <summary>Removes an instance from the current user's roster.</summary>
    /// <param name="promotedId">Id of the promotion record to remove.</param>
    /// <returns>True when the record was deleted; false when it did not exist.</returns>
    public Task<bool> DeletePromoted(string promotedId)
        => _entityService.DeletePromotedAsync(promotedId, Context.ConnectionAborted);

    /// <summary>Archives an instance.</summary>
    /// <remarks>Its streams and promotion records are removed too, with the tapes preserved. Each deletion reports its own event, so the roster and catalog update without a refetch.</remarks>
    /// <param name="instanceId">Id of the instance to archive.</param>
    /// <returns>True when the instance was deleted; false when it did not exist.</returns>
    public Task<bool> DeleteInstance(string instanceId)
        => _entityService.DeleteInstanceAsync(instanceId, Context.ConnectionAborted);

    /// <summary>Deletes an archetype.</summary>
    /// <remarks>
    /// An archetype an instance references is not deleted: the outcome names the instances, so the browser can
    /// tell the user what to remove first. A deletion reports its own event, so the catalog updates without a
    /// refetch.
    /// </remarks>
    /// <param name="archetypeId">Id of the archetype to delete.</param>
    /// <returns>The outcome. Never null.</returns>
    public Task<DeleteArchetypeResult> DeleteArchetype(string archetypeId)
        => _entityService.DeleteArchetypeAsync(archetypeId, Context.ConnectionAborted);

    /// <summary>Renames a stream.</summary>
    /// <param name="streamId">Id of the stream to rename.</param>
    /// <param name="name">The new display name.</param>
    /// <returns>The renamed stream, or null when it does not exist.</returns>
    public Task<EventStream?> RenameStream(string streamId, string name)
        => _entityService.RenameEventStreamAsync(streamId, name, Context.ConnectionAborted);

    /// <summary>Deletes a stream's metadata entity.</summary>
    /// <param name="streamId">Id of the stream to archive.</param>
    /// <returns>True when the entity was archived; false when it did not exist.</returns>
    public Task<bool> ArchiveStream(string streamId)
        => _entityService.ArchiveEventStreamAsync(streamId, Context.ConnectionAborted);

    /// <summary>Gets an archetype's config surface.</summary>
    /// <param name="archetypeId">Id of the archetype.</param>
    /// <returns>The config surface, carrying the extracted inputs and any issue. Never null.</returns>
    public Task<ConfigSurfaceDto> GetConfigSurface(string archetypeId)
        => _configService.GetConfigSurfaceAsync(archetypeId, Context.ConnectionAborted);

    /// <summary>Updates an instance's profile.</summary>
    /// <param name="instanceId">Id of the instance.</param>
    /// <param name="profile">The profile to save.</param>
    /// <returns>The update result, carrying the instance and any issue. Never null.</returns>
    public Task<UpdateProfileResult> UpdateInstanceProfile(string instanceId, Profile profile)
        => _configService.UpdateInstanceProfileAsync(instanceId, profile, Context.ConnectionAborted);

    /// <summary>Validates an instance's stored profile.</summary>
    /// <remarks>Read-only, so the catalog can flag profile issues without saving.</remarks>
    /// <param name="instanceId">Id of the instance.</param>
    /// <returns>The issues found. Empty when the profile is valid. Never null.</returns>
    public Task<IReadOnlyList<ConfigIssueDto>> ValidateInstanceProfile(string instanceId)
        => _configService.ValidateInstanceProfileAsync(instanceId, Context.ConnectionAborted);

    /// <summary>Lists the types that can hold pools.</summary>
    /// <remarks>The pool creation flow picks its type from this list, so a type that gains pool support appears without a UI change.</remarks>
    /// <returns>The pool-eligible type names. Empty when no type supports pooling. Never null.</returns>
    public Task<IReadOnlyList<PoolTypeSummaryDto>> GetPoolTypes()
    {
        // The definition is resolved once per type: the entry fields and the id placeholder both come from it.
        IReadOnlyList<PoolTypeSummaryDto> types = _typeRegistry.GetPoolEligibleTypes()
            .Select(type =>
            {
                IPoolTypeDefinition? definition = _typeRegistry.ResolvePoolTypeDefinition(type.TypeName);

                return new PoolTypeSummaryDto(
                    type.TypeName,
                    type.Label,
                    definition?.EntryIdPlaceholder ?? "entry-id",
                    ToEntryFieldDtos(definition));
            })
            .ToList();

        return Task.FromResult(types);
    }

    private static IReadOnlyList<PoolEntryFieldDto> ToEntryFieldDtos(IPoolTypeDefinition? definition) =>
        (definition?.PoolEntryFields ?? [])
            .Select(field => new PoolEntryFieldDto(
                field.Key,
                field.Label,
                field.Tooltip,
                field.Placeholder,
                field.Required,
                field.Widget?.ToString(),
                field.TargetTypeName))
            .ToList();

    /// <summary>Lists the pools for a type.</summary>
    /// <param name="typeName">The type name to filter by.</param>
    /// <param name="scope">The scope to read. Null merges both scopes.</param>
    /// <returns>The pools. Empty when none exist. Never null.</returns>
    public async Task<IReadOnlyList<PoolDescriptorDto>> GetPools(string typeName, ComponentScope? scope)
    {
        IReadOnlyList<PoolDescriptor> pools = await _poolService.ListPoolsAsync(
            typeName, scope, Context.ConnectionAborted);

        return pools.Select(ToPoolDescriptorDto).ToList();
    }

    /// <summary>Lists the adapter keys the client process can resolve.</summary>
    /// <remarks>The endpoint editor offers exactly these, so an endpoint entry cannot name an adapter this host lacks.</remarks>
    /// <returns>The registered adapter keys. Empty when none is registered. Never null.</returns>
    public Task<IReadOnlyList<string>> GetAdapterKeys()
        => Task.FromResult(_adapterRegistry.Keys);

    /// <summary>Reports whether an endpoint has a stored credential.</summary>
    /// <remarks>
    /// The answer comes from the store belonging to the entry's pool scope, because that is the host that will
    /// dispatch with it. Reporting a local-scope answer for a server-scope endpoint would claim a credential the
    /// server does not have.
    /// </remarks>
    /// <param name="poolId">The id of the pool holding the endpoint entry.</param>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified.</param>
    /// <returns>True when a credential is stored where the endpoint dispatches. The value is never returned.</returns>
    public async Task<bool> HasEndpointSecret(string poolId, string endpointEntryId)
    {
        ComponentScope scope = await RequirePoolScopeAsync(poolId);
        return await _secrets.HasAsync(scope, endpointEntryId, Context.ConnectionAborted);
    }

    /// <summary>Stores an endpoint's credential where the endpoint dispatches.</summary>
    /// <remarks>
    /// A server-scope credential leaves this process for the server in the clear, with no transport security and no
    /// caller authentication.
    /// </remarks>
    /// <param name="poolId">The id of the pool holding the endpoint entry.</param>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified.</param>
    /// <param name="apiKey">The credential to store.</param>
    /// <returns>A task that completes when the credential is written.</returns>
    public async Task SetEndpointSecret(string poolId, string endpointEntryId, string apiKey)
    {
        ComponentScope scope = await RequirePoolScopeAsync(poolId);
        await _secrets.SetAsync(scope, endpointEntryId, apiKey, Context.ConnectionAborted);
    }

    /// <summary>Removes an endpoint's credential from where the endpoint dispatches.</summary>
    /// <param name="poolId">The id of the pool holding the endpoint entry.</param>
    /// <param name="endpointEntryId">The endpoint entry's id, unqualified.</param>
    /// <returns>True when a credential was removed; false when the endpoint had none.</returns>
    public async Task<bool> ClearEndpointSecret(string poolId, string endpointEntryId)
    {
        ComponentScope scope = await RequirePoolScopeAsync(poolId);
        return await _secrets.DeleteAsync(scope, endpointEntryId, Context.ConnectionAborted);
    }

    /// <summary>Reads the scope of a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <returns>The pool's scope.</returns>
    /// <exception cref="InvalidOperationException">Neither scope holds the pool.</exception>
    private async Task<ComponentScope> RequirePoolScopeAsync(string poolId)
    {
        PoolDescriptor? descriptor = await _poolService.FindPoolAsync(poolId, Context.ConnectionAborted);

        if (descriptor is null)
            throw new InvalidOperationException($"Pool '{poolId}' was not found in any scope.");

        return descriptor.ComponentScope;
    }

    /// <summary>Creates a pool.</summary>
    /// <param name="typeName">The type name the pool holds entries for.</param>
    /// <param name="scope">The pool's scope.</param>
    /// <param name="name">The pool's display name.</param>
    /// <returns>The created pool descriptor. Never null.</returns>
    public async Task<PoolDescriptorDto> CreatePool(string typeName, ComponentScope scope, string name)
    {
        PoolDescriptor descriptor = await _poolService.CreatePoolAsync(
            typeName, scope, name, Context.ConnectionAborted);
        return ToPoolDescriptorDto(descriptor);
    }

    /// <summary>Renames a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="newName">The new display name.</param>
    /// <returns>A task that completes when the rename is done.</returns>
    public Task RenamePool(string poolId, string newName)
        => _poolService.RenamePoolAsync(poolId, newName, Context.ConnectionAborted);

    /// <summary>Deletes a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <returns>A task that completes when the deletion is done.</returns>
    public Task DeletePool(string poolId)
        => _poolService.DeletePoolAsync(poolId, Context.ConnectionAborted);

    /// <summary>Gets a pool's entries.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <returns>The pool's entries. Empty when the pool holds none. Never null.</returns>
    public async Task<IReadOnlyList<PoolEntryDto>> GetPoolEntries(string poolId)
    {
        IReadOnlyList<PoolEntry> entries = await _poolService.GetPoolEntriesAsync(poolId, Context.ConnectionAborted);
        return entries.Select(ToPoolEntryDto).ToList();
    }

    /// <summary>Gets a single entry from a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entryId">The entry's id.</param>
    /// <returns>The entry, or null when the pool or entry does not exist.</returns>
    public async Task<PoolEntryDto?> GetPoolEntry(string poolId, string entryId)
    {
        PoolEntry? entry = await _poolService.GetEntryAsync(poolId, entryId, Context.ConnectionAborted);
        return entry is null ? null : ToPoolEntryDto(entry);
    }

    /// <summary>Adds an entry to a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entry">The entry to add.</param>
    /// <returns>The added entry. Never null.</returns>
    public async Task<PoolEntryDto> AddPoolEntry(string poolId, PoolEntryDto entry)
    {
        PoolEntry poolEntry = new() { Id = entry.Id, Properties = entry.Properties };
        await _poolService.AddEntryAsync(poolId, poolEntry, Context.ConnectionAborted);

        // The store may have rewritten the entry, so the reply is read back rather than echoed: the UI shows what
        // was saved, not what was typed.
        return await ReadBackAsync(poolId, poolEntry.Id);
    }

    /// <summary>Updates an entry in a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entry">The entry to store.</param>
    /// <returns>The updated entry. Never null.</returns>
    public async Task<PoolEntryDto> UpdatePoolEntry(string poolId, PoolEntryDto entry)
    {
        PoolEntry poolEntry = new() { Id = entry.Id, Properties = entry.Properties };
        await _poolService.UpdateEntryAsync(poolId, poolEntry, Context.ConnectionAborted);
        return await ReadBackAsync(poolId, poolEntry.Id);
    }

    /// <summary>Replaces an entry in a pool, allowing its id to change.</summary>
    /// <remarks>The store performs the replacement as one write, so a rename never leaves the pool short an entry.</remarks>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="originalId">The id of the entry being replaced.</param>
    /// <param name="entry">The entry to store in its place.</param>
    /// <returns>The updated entry. Never null.</returns>
    public async Task<PoolEntryDto> RenamePoolEntry(string poolId, string originalId, PoolEntryDto entry)
    {
        PoolEntry poolEntry = new() { Id = entry.Id, Properties = entry.Properties };
        await _poolService.RenameEntryAsync(poolId, originalId, poolEntry, Context.ConnectionAborted);
        return await ReadBackAsync(poolId, poolEntry.Id);
    }

    /// <summary>Removes an entry from a pool.</summary>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entryId">Id of the entry to remove.</param>
    /// <returns>A task that completes when the removal is done.</returns>
    public Task RemovePoolEntry(string poolId, string entryId)
        => _poolService.RemoveEntryAsync(poolId, entryId, Context.ConnectionAborted);

    /// <summary>Reads a just-written entry back out of its pool.</summary>
    /// <remarks>
    /// A write can rewrite what it stores - an endpoint's base URL gains its scheme - so the reply carries the
    /// stored entry rather than the one the caller sent. A missing entry means the store did not keep it, which no
    /// write path does, so it is reported rather than answered with an empty value.
    /// </remarks>
    /// <param name="poolId">The pool's immutable id.</param>
    /// <param name="entryId">The id of the entry that was written.</param>
    /// <returns>The stored entry. Never null.</returns>
    /// <exception cref="InvalidOperationException">The pool no longer holds the entry.</exception>
    private async Task<PoolEntryDto> ReadBackAsync(string poolId, string entryId)
    {
        PoolEntry? stored = await _poolService.GetEntryAsync(poolId, entryId, Context.ConnectionAborted);

        if (stored is null)
            throw new InvalidOperationException($"Pool '{poolId}' did not keep entry '{entryId}'.");

        return ToPoolEntryDto(stored);
    }

    private static PoolDescriptorDto ToPoolDescriptorDto(PoolDescriptor descriptor) =>
        new(descriptor.Id, descriptor.Name, descriptor.TypeName, descriptor.ComponentScope);

    private static PoolEntryDto ToPoolEntryDto(PoolEntry entry) =>
        new(entry.Id, entry.Properties);
}
