using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Projections;
using Spondere.Abstractions.Types.Resources;
using Spondere.Client.Engine.Validation;
using Spondere.Client.Events;
using Spondere.Client.Projections;
using Spondere.Client.Services.Config;
using Spondere.Client.Services.Entities;
using Spondere.Client.Services.Pools;
using Spondere.Client.Services.Projections;
using Spondere.Client.Triggers;
using Spondere.Client.Config;
using Spondere.Client.Config.Registries;
using Spondere.Core.Config;
using Spondere.Core.Content;
using Spondere.Core.Entities;
using Spondere.Core.Events;
using Spondere.Core.Graphs;
using Spondere.Client.Engine.Registries;
using Spondere.Client.Engine.Runtime;
using Spondere.Nodes;

namespace Spondere.Client.Services.Runs;

/// <summary>Owns the runtime lifecycle of every stream.</summary>
/// <remarks>
/// One instance manages all stream runtimes, keyed by stream id. Building a runtime reads the stream's instance,
/// the instance's archetype, the archetype's graph, and the archetype's control trigger bindings: fetch, verify the
/// graph hash, extract the config surface, reconstruct the effective profile, validate, resolve, then construct and
/// initialize the runtime and bind its catalog triggers.
/// A runtime is built on demand, when a trigger first fires, and every trigger path ensures it the same way. No
/// caller builds a runtime itself.
/// The service is the only seam the UI has onto the runtime, the trigger router, and the registries. The
/// registries are composed at the composition root and injected here; the service consumes them rather than
/// owning them.
/// </remarks>
public sealed class RunService
{
    private readonly EntityService _entityService;
    private readonly ProjectionDefinitionRegistry _definitionRegistry;
    private readonly EventBusRegistry _busRegistry;
    private readonly IContentStore _contentStore;
    private readonly ProjectionService _projectionService;
    private readonly NodeRegistry _nodeRegistry;
    private readonly CapabilityRegistry _capabilityRegistry;
    private readonly GraphTypeRegistry _graphTypeRegistry;
    private readonly TriggerRouter _triggerRouter;
    private readonly PoolService _poolService;
    private readonly StreamConfigService _streamConfigService;
    private readonly ILogger<RunService> _logger;
    private readonly ILoggerFactory _loggerFactory;

    private readonly Dictionary<string, StreamRuntime> _runtimes = [];
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _runtimeGuards = [];

    private readonly ConcurrentDictionary<string, string> _streamStatuses = [];

    /// <summary>Raised on every run lifecycle transition for a stream.</summary>
    /// <remarks>Carries the stream id and the new status. The status vocabulary matches the projection's run status, so the roster and the viewport agree on the names.</remarks>
    public event Action<string, string>? RunStateChanged;

    /// <summary>Raised when a stream's runtime is created or released.</summary>
    /// <remarks>Carries the stream id and whether a runtime now exists. Global scope: the roster and catalog rows show the indicator for streams whose viewport is not open.</remarks>
    public event Action<string, bool>? RuntimeStateChanged;

    internal RunService(
        EntityService entityService,
        ProjectionDefinitionRegistry definitionRegistry,
        EventBusRegistry busRegistry,
        IContentStore contentStore,
        ProjectionService projectionService,
        NodeRegistry nodeRegistry,
        CapabilityRegistry capabilityRegistry,
        GraphTypeRegistry graphTypeRegistry,
        TriggerRouter triggerRouter,
        PoolService poolService,
        StreamConfigService streamConfigService,
        ILoggerFactory loggerFactory,
        ILogger<RunService> logger)
    {
        _entityService = entityService;
        _definitionRegistry = definitionRegistry;
        _busRegistry = busRegistry;
        _contentStore = contentStore;
        _projectionService = projectionService;
        _nodeRegistry = nodeRegistry;
        _capabilityRegistry = capabilityRegistry;
        _graphTypeRegistry = graphTypeRegistry;
        _triggerRouter = triggerRouter;
        _poolService = poolService;
        _streamConfigService = streamConfigService;
        _loggerFactory = loggerFactory;
        _logger = logger;

        _entityService.OnEventStreamDeleted += OnEventStreamDeleted;
    }

    /// <summary>Creates a stream's runtime, building it on the first call.</summary>
    /// <remarks>
    /// Idempotent: a stream that already has a runtime returns it rather than building a second.
    /// This is the one creation path. A trigger firing and a UI action both call it, so a stream cannot acquire
    /// two runtimes through two different routes.
    /// The check and the build are one atomic scope per stream, because two fires can arrive together and both
    /// find no runtime. The scope is held across the store reads: building a runtime happens once per stream, so
    /// the contention is a rare event, not a hot path.
    /// The effective profile is the instance's profile with the stream's recorded config overrides applied, so a
    /// stream override never mutates the instance. Pool entries are resolved by the config resolver through the
    /// pool service.
    /// A trigger node is a graph node whose descriptor declares <c>IsTrigger</c>. Each one binds to the trigger
    /// definition its resolved config names, so a graph with several trigger nodes binds each to its own
    /// definition.
    /// The archetype is verified against its recorded hash together with its projections and control trigger
    /// bindings, so an archetype whose bindings changed is revalidated instead of running against a structure
    /// validation never saw.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream to run on.</param>
    /// <param name="cancellationToken">Cancels the reads and the resolution.</param>
    /// <returns>Exists when the stream has a runtime, or Failed with the reason. Never null.</returns>
    public async Task<BuildRuntimeResult> CreateRuntimeAsync(
        string eventStreamId,
        CancellationToken cancellationToken)
    {
        SemaphoreSlim guard = _runtimeGuards.GetOrAdd(eventStreamId, _ => new SemaphoreSlim(1, 1));

        await guard.WaitAsync(cancellationToken);
        try
        {
            if (_runtimes.ContainsKey(eventStreamId))
                return BuildRuntimeResult.Exists;

            return await BuildRuntimeAsync(eventStreamId, cancellationToken);
        }
        finally
        {
            guard.Release();
        }
    }

    /// <summary>Releases a stream's runtime.</summary>
    /// <remarks>
    /// The one release path: it drops the stream's routes, disposes the bus subscription, and disposes the runtime,
    /// so nothing keeps a reference to a runtime that no longer runs.
    /// Releasing a runtime whose run is in flight abandons that run. The caller asks the user first; this method
    /// does not stop the run on the user's behalf, because stopping and releasing are different intents.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream whose runtime is released.</param>
    /// <param name="cancellationToken">Cancels the release.</param>
    /// <returns>Absent when the stream has no runtime, or Failed with the reason. Never null.</returns>
    public async Task<BuildRuntimeResult> DisposeRuntimeAsync(
        string eventStreamId,
        CancellationToken cancellationToken)
    {
        SemaphoreSlim guard = _runtimeGuards.GetOrAdd(eventStreamId, _ => new SemaphoreSlim(1, 1));

        await guard.WaitAsync(cancellationToken);
        try
        {
            if (!TryGetStreamRuntime(eventStreamId, out StreamRuntime? streamRuntime))
                return BuildRuntimeResult.Absent;

            ReleaseRuntime(eventStreamId, streamRuntime);
            return BuildRuntimeResult.Absent;
        }
        finally
        {
            guard.Release();
        }
    }

    /// <summary>Reports which streams have a runtime.</summary>
    /// <remarks>The browser seeds its runtime indicators from this on connect, so a refresh shows which streams are live.</remarks>
    /// <returns>The ids of the streams that have a runtime. Empty when none do. Never null.</returns>
    public IReadOnlyList<string> GetRuntimeStreamIds()
        => _runtimes.Keys.ToList();

    /// <summary>Reports whether a stream's runtime has a run in flight.</summary>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <returns>True when the stream has a runtime with a run in flight; false otherwise.</returns>
    public bool HasActiveRun(string eventStreamId)
        => TryGetStreamRuntime(eventStreamId, out StreamRuntime? streamRuntime)
            && streamRuntime.Runtime.HasActiveRun;

    /// <summary>Fires a projection input control into the trigger node the archetype binds it to.</summary>
    /// <remarks>
    /// The UI sends a control id and a payload; it never names a trigger node. The archetype's control
    /// trigger bindings resolve the control to the node, and the runtime invokes that node with the payload.
    /// The binding is read outside the graph hash, so a binding left pointing at a removed node passes the hash
    /// check and fails here instead: the runtime's node lookup throws, and the failure is reported as a failed
    /// fire rather than escaping. That is an expected outcome - the binding was valid when it was saved and the
    /// graph changed since.
    /// The payload is passed through untouched. Parsing it belongs to the trigger node.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream to fire on.</param>
    /// <param name="controlId">Id of the projection input control that fired.</param>
    /// <param name="payload">Payload for the trigger node, or null.</param>
    /// <param name="cancellationToken">Cancels the runtime ensure.</param>
    /// <returns>The fire result. Never null.</returns>
    public async Task<FireControlResult> FireControlAsync(
        string eventStreamId,
        string controlId,
        object? payload,
        CancellationToken cancellationToken)
    {
        BuildRuntimeResult built = await CreateRuntimeAsync(eventStreamId, cancellationToken);
        if (built.Status == BuildRuntimeStatus.Failed)
        {
            _logger.LogError(
                "Cannot fire control {ControlId} on stream {EventStreamId}: {Error}",
                controlId, eventStreamId, built.Error);
            return FireControlResult.RuntimeCreationFailed(controlId, built.Error!);
        }

        if (!TryGetStreamRuntime(eventStreamId, out StreamRuntime? streamRuntime))
        {
            _logger.LogError(
                "Stream {EventStreamId} lost its runtime between the ensure and the fire",
                eventStreamId);
            return FireControlResult.RuntimeCreationFailed(
                controlId, $"Stream {eventStreamId} has no runtime");
        }

        string? triggerNodeId = ResolveTriggerNodeId(streamRuntime.Archetype, controlId);
        if (triggerNodeId is null)
        {
            _logger.LogWarning(
                "Control {ControlId} on stream {EventStreamId} is bound to no trigger node",
                controlId, eventStreamId);
            return FireControlResult.NoBinding(controlId);
        }

        string? triggerKey = ResolveTriggerKey(streamRuntime.Archetype, controlId);

        try
        {
            streamRuntime.Runtime.InvokeTriggerNode(triggerNodeId, payload, triggerKey);
        }
        catch (KeyNotFoundException)
        {
            _logger.LogError(
                "Control {ControlId} on stream {EventStreamId} is bound to node {NodeId}, which is not in the graph",
                controlId, eventStreamId, triggerNodeId);
            return FireControlResult.Failed(
                controlId, $"Trigger node '{triggerNodeId}' is not in the graph");
        }

        return FireControlResult.Fired(controlId);
    }

    /// <summary>Stops a stream's run.</summary>
    /// <remarks>Does nothing when the stream has no runtime.</remarks>
    /// <param name="eventStreamId">Id of the stream to stop.</param>
    /// <param name="reason">Reason for the stop, or null.</param>
    public void StopRun(string eventStreamId, string? reason = null)
    {
        if (!_runtimes.TryGetValue(eventStreamId, out StreamRuntime? streamRuntime))
            return;

        streamRuntime.Runtime.RequestStopRun(reason);
    }

    /// <summary>Maps an event type to the run status it reports.</summary>
    /// <param name="eventType">The event type name.</param>
    /// <returns>The run status, or null when the event type is unrelated to the run lifecycle.</returns>
    private static string? RunStatusOf(string eventType) =>
        eventType switch
        {
            StructuralEventTypes.RunStarted => "Running",
            StructuralEventTypes.RunCompleted => "Completed",
            StructuralEventTypes.RunAborted => "Aborted",
            _ => null,
        };

    /// <summary>Resolves the trigger node a control is bound to.</summary>
    /// <param name="archetype">The archetype whose bindings are read.</param>
    /// <param name="controlId">Id of the projection input control.</param>
    /// <returns>The bound trigger node id, or null when the archetype binds the control to no node.</returns>
    private static string? ResolveTriggerNodeId(Archetype archetype, string controlId)
    {
        IReadOnlyList<ControlTriggerBinding>? bindings = archetype.ControlTriggerBindings?.Bindings;
        if (bindings is null)
            return null;

        foreach (ControlTriggerBinding binding in bindings)
        {
            if (binding.ControlId == controlId)
                return binding.TriggerNodeId;
        }

        return null;
    }

    /// <summary>Resolves the trigger key a control carries.</summary>
    /// <remarks>
    /// Reads the control's <c>TriggerKey</c> from the projection descriptor, defaulting to the control's Id
    /// when no key is set.
    /// </remarks>
    /// <param name="archetype">The archetype whose projections are read.</param>
    /// <param name="controlId">Id of the projection input control.</param>
    /// <returns>The trigger key, or null when the control is not found on any declared projection.</returns>
    private string? ResolveTriggerKey(Archetype archetype, string controlId)
    {
        if (archetype.Projections is null || archetype.Projections.Count == 0)
            return null;

        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>> controlsByProjectionId =
            _definitionRegistry.GetControlsByProjectionId();

        foreach (string projectionId in archetype.Projections)
        {
            if (!controlsByProjectionId.TryGetValue(projectionId, out IReadOnlyList<ProjectionControlDescriptor>? controls))
                continue;

            foreach (ProjectionControlDescriptor control in controls)
            {
                if (control.Id == controlId)
                    return control.TriggerKey ?? control.Id;
            }
        }

        return null;
    }

    /// <summary>Builds and starts a stream's runtime from its archetype.</summary>
    /// <remarks>Runs inside the stream's runtime guard, so the caller owns the mutual exclusion.</remarks>
    /// <param name="eventStreamId">Id of the stream to build the runtime for.</param>
    /// <param name="cancellationToken">Cancels the reads and the resolution.</param>
    /// <returns>An ensure result carrying the built runtime and its archetype, or a failure carrying the reason. Never null.</returns>
    private async Task<BuildRuntimeResult> BuildRuntimeAsync(
        string eventStreamId,
        CancellationToken cancellationToken)
    {
        EventStream? stream = await _entityService.GetEventStreamAsync(eventStreamId, cancellationToken);
        if (stream?.InstanceRef is null)
            return BuildRuntimeResult.Failed($"Stream {eventStreamId} has no instance");

        Instance? instance = await _entityService.GetInstanceAsync(stream.InstanceRef, cancellationToken);
        if (instance is null)
            return BuildRuntimeResult.Failed($"Instance {stream.InstanceRef} not found");

        Archetype? archetype = await _entityService.GetArchetypeAsync(instance.ArchetypeRef, cancellationToken);
        if (archetype is null)
            return BuildRuntimeResult.Failed($"Archetype {instance.ArchetypeRef} not found");

        ValidationOutcome hashOutcome = GraphValidator.VerifyGraphHash(
            archetype.Graph,
            _nodeRegistry,
            _graphTypeRegistry,
            archetype.Projections,
            archetype.ControlTriggerBindings,
            _definitionRegistry.GetControlsByProjectionId());
        if (hashOutcome.Graph is null)
        {
            _logger.LogError("Graph hash verification failed for archetype {ArchetypeId}", archetype.Id);
            return BuildRuntimeResult.Failed("Graph hash verification failed");
        }

        IValidatedGraph validatedGraph = hashOutcome.Graph;

        StreamConfigResolution resolution = await ResolveStreamConfigAsync(
            archetype, instance, eventStreamId, cancellationToken);
        if (!resolution.IsResolved)
        {
            foreach (ConfigIssue issue in resolution.Issues)
            {
                _logger.LogError(
                    "Config resolution failed for instance {InstanceId}: {IssueType} on {Key} - {Message}",
                    instance.Id, issue.IssueType, issue.Key, issue.Message);
            }

            return BuildRuntimeResult.Failed(resolution.Error!);
        }

        IEventBus bus = _busRegistry.GetOrCreate(eventStreamId);

        GraphRuntime runtime = new(bus, _loggerFactory, validatedGraph, _nodeRegistry, _capabilityRegistry, _contentStore, eventStreamId, resolution.Config!);

        runtime.ContentStreamCreated += contentStream =>
            _projectionService.OnContentStreamCreated(eventStreamId, contentStream);

        runtime.Init();

        BindTriggerNodes(
            validatedGraph.ArchetypeGraph,
            resolution.Config!,
            eventStreamId,
            runtime,
            resolution.ControlBoundNodeIds);

        IDisposable subscription = bus.Subscribe(RaiseRunStateChanged);
        IDisposable configSubscription = bus.Subscribe(OnStreamConfigChanged);

        _runtimes[eventStreamId] = new StreamRuntime(runtime, archetype, subscription, configSubscription);

        _logger.LogInformation("Runtime started for stream {EventStreamId}", eventStreamId);
        RuntimeStateChanged?.Invoke(eventStreamId, true);

        return BuildRuntimeResult.Exists;
    }

    /// <summary>Resolves a stream's effective config against its archetype.</summary>
    /// <remarks>
    /// The chain a run's config goes through: extract the surface, fold the stream's overrides onto the instance's
    /// profile, validate the effective profile, then resolve it. Both the build path and the config push run it, so
    /// the config a runtime starts with and the config it is handed later come from one rule.
    /// The first stage that reports an issue ends the chain, so a later stage never runs on a surface that is
    /// already known to be defective.
    /// </remarks>
    /// <param name="archetype">The archetype whose graph supplies the config surface.</param>
    /// <param name="instance">The instance whose profile is the base the overrides apply to.</param>
    /// <param name="eventStreamId">Id of the stream whose overrides are folded in.</param>
    /// <param name="cancellationToken">Cancels the reads, the validation, and the resolution.</param>
    /// <returns>The resolved config, or the issues that ended the chain. Never null.</returns>
    private async Task<StreamConfigResolution> ResolveStreamConfigAsync(
        Archetype archetype,
        Instance instance,
        string eventStreamId,
        CancellationToken cancellationToken)
    {
        ExtractionOutcome extraction = ConfigSurfaceExtractor.Extract(
            archetype.Graph,
            _nodeRegistry,
            _graphTypeRegistry,
            archetype.ControlTriggerBindings,
            _definitionRegistry.GetControlsByProjectionId(),
            archetype.Projections);
        if (extraction.HasIssues)
            return StreamConfigResolution.Failed("Config surface extraction failed", extraction.Issues);

        Profile effectiveProfile = await _streamConfigService.ReconstructEffectiveProfileAsync(
            eventStreamId, instance.Profile, cancellationToken);

        ConfigValidator validator = new(_poolService);
        ConfigValidationReport configReport = await validator.ValidateAsync(
            extraction.Surface, effectiveProfile, cancellationToken);
        if (configReport.HasIssues)
            return StreamConfigResolution.Failed("Config validation failed", configReport.Issues);

        ConfigResolver resolver = new(_graphTypeRegistry, _poolService);
        ResolutionResult resolution = await resolver.ResolveAsync(
            extraction.Surface, effectiveProfile, cancellationToken);
        if (resolution.HasIssues)
            return StreamConfigResolution.Failed("Config resolution failed", resolution.Issues);

        return StreamConfigResolution.Resolved(extraction.Surface, resolution.Config);
    }

    /// <summary>Reads a stream's runtime and the archetype it was built from.</summary>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <param name="streamRuntime">The stream's runtime and archetype, or null when the stream has no runtime.</param>
    /// <returns>True when the stream has a runtime; false otherwise.</returns>
    private bool TryGetStreamRuntime(string eventStreamId, [NotNullWhen(true)] out StreamRuntime? streamRuntime)
        => _runtimes.TryGetValue(eventStreamId, out streamRuntime);

    /// <summary>Drops a deleted stream's runtime and its guard.</summary>
    /// <remarks>
    /// A deleted stream's runtime is never reached again, so it is released with the stream rather than left in
    /// the tables. The guard goes with it, because a stream id is not reused.
    /// </remarks>
    /// <param name="eventStreamId">Id of the deleted stream.</param>
    private void OnEventStreamDeleted(string eventStreamId)
    {
        if (TryGetStreamRuntime(eventStreamId, out StreamRuntime? streamRuntime))
            ReleaseRuntime(eventStreamId, streamRuntime);

        _runtimeGuards.TryRemove(eventStreamId, out SemaphoreSlim? _);
    }

    /// <summary>Releases one stream runtime and raises the lifecycle event.</summary>
    /// <remarks>
    /// The single release path, called by the dispose action and by stream deletion, so a runtime is never
    /// released halfway. The order matters: the routes go first, so nothing can fire into the runtime while it is
    /// being torn down; then the subscription, so no further event reaches the run state handler; then the runtime
    /// itself.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream whose runtime is released.</param>
    /// <param name="streamRuntime">The runtime to release.</param>
    private void ReleaseRuntime(string eventStreamId, StreamRuntime streamRuntime)
    {
        _triggerRouter.Unbind(eventStreamId);
        streamRuntime.ConfigSubscription.Dispose();
        streamRuntime.Subscription.Dispose();
        streamRuntime.Runtime.Dispose();

        _runtimes.Remove(eventStreamId);

        _logger.LogInformation("Runtime released for stream {EventStreamId}", eventStreamId);
        RuntimeStateChanged?.Invoke(eventStreamId, false);
    }

    private void RaiseRunStateChanged(string eventStreamId, EventEnvelope envelope)
    {
        string? status = RunStatusOf(envelope.Type);
        if (status is null)
            return;

        _streamStatuses[eventStreamId] = status;
        RunStateChanged?.Invoke(eventStreamId, status);
    }

    /// <summary>Starts a config re-resolve for a stream whose tape recorded an override.</summary>
    /// <remarks>
    /// The bus notifies synchronously and its handler cannot await, so the re-resolve runs as its own task. A
    /// fault therefore has no caller to reach: it is caught and logged inside the re-resolve, never surfaced
    /// through the append, whose caller is the user's own write.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream that changed.</param>
    /// <param name="envelope">The event the bus appended.</param>
    private void OnStreamConfigChanged(string eventStreamId, EventEnvelope envelope)
    {
        if (envelope.Type != StructuralEventTypes.ConfigChanged)
            return;

        _ = ReResolveConfigAsync(eventStreamId);
    }

    /// <summary>Re-resolves a stream's effective config and pushes it to the live runtime.</summary>
    /// <remarks>
    /// Runs inside the stream's runtime guard, so a push cannot interleave with a build or a release. A stream
    /// with no runtime has nothing to push to, and the next build resolves the config from the tape anyway.
    /// The push is gated on the whole chain: an edit that validation or resolution rejects never reaches the
    /// runtime, which keeps the config it already holds. The trigger routes are re-bound from the pushed config,
    /// because a binding is config-shaped data.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream to re-resolve.</param>
    private async Task ReResolveConfigAsync(string eventStreamId)
    {
        try
        {
            SemaphoreSlim guard = _runtimeGuards.GetOrAdd(eventStreamId, _ => new SemaphoreSlim(1, 1));

            await guard.WaitAsync();
            try
            {
                if (!TryGetStreamRuntime(eventStreamId, out StreamRuntime? streamRuntime))
                {
                    _logger.LogInformation(
                        "Stream {EventStreamId} recorded a config override with no runtime; the next build resolves it",
                        eventStreamId);
                    return;
                }

                EventStream? stream = await _entityService.GetEventStreamAsync(eventStreamId, CancellationToken.None);
                if (stream?.InstanceRef is null)
                {
                    _logger.LogWarning(
                        "Cannot re-resolve config for stream {EventStreamId}: the stream has no instance reference",
                        eventStreamId);
                    return;
                }

                Instance? instance = await _entityService.GetInstanceAsync(stream.InstanceRef, CancellationToken.None);
                if (instance is null)
                {
                    _logger.LogWarning(
                        "Cannot re-resolve config for stream {EventStreamId}: instance {InstanceId} not found",
                        eventStreamId, stream.InstanceRef);
                    return;
                }

                StreamConfigResolution resolution = await ResolveStreamConfigAsync(
                    streamRuntime.Archetype, instance, eventStreamId, CancellationToken.None);

                if (!resolution.IsResolved)
                {
                    foreach (ConfigIssue issue in resolution.Issues)
                    {
                        _logger.LogWarning(
                            "Config push refused for stream {EventStreamId}: {IssueType} on {Key} - {Message}. Keeping the resolved config in force.",
                            eventStreamId, issue.IssueType, issue.Key, issue.Message);
                    }

                    return;
                }

                streamRuntime.Runtime.UpdateResolvedConfig(resolution.Config!);

                _triggerRouter.Unbind(eventStreamId);
                BindTriggerNodes(
                    streamRuntime.Archetype.Graph,
                    resolution.Config!,
                    eventStreamId,
                    streamRuntime.Runtime,
                    resolution.ControlBoundNodeIds);

                _logger.LogInformation("Pushed resolved config to runtime for stream {EventStreamId}", eventStreamId);
            }
            finally
            {
                guard.Release();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Re-resolving config for stream {EventStreamId} failed; the runtime keeps the config it holds",
                eventStreamId);
        }
    }

    /// <summary>Gets the latest run status per stream.</summary>
    /// <remarks>The browser seeds its status map from this on connect, so a refresh or a reconnect reflects the runs already in flight.</remarks>
    /// <returns>The status per stream id. Empty when no run has reported a status. Never null.</returns>
    public IReadOnlyDictionary<string, string> GetStreamStatuses()
        => new Dictionary<string, string>(_streamStatuses);

    /// <summary>Binds every trigger node of a graph to the trigger definition its config names.</summary>
    /// <remarks>
    /// A trigger node declares <c>IsTrigger</c> on its descriptor and names its trigger definition in a
    /// <c>binding</c> value field. The resolved config carries that reference pool-validated and typed, so the
    /// binding resolves from it rather than from the profile's raw value.
    /// A trigger node has one binding. A node a projection input control fires is reached through the
    /// archetype's control trigger bindings, which name the node directly, so it is not also registered with the
    /// trigger router: the control owns it, and a second route would fire the same node from two places.
    /// A trigger node with neither binding is left unbound: nothing fires it, and the graph cannot be invoked
    /// through that node.
    /// </remarks>
    /// <param name="graph">The graph whose trigger nodes to bind.</param>
    /// <param name="resolvedConfig">The graph's resolved config.</param>
    /// <param name="eventStreamId">Id of the stream the runtime runs on.</param>
    /// <param name="runtime">The runtime that owns the graph's nodes.</param>
    /// <param name="controlBoundNodeIds">Ids of the nodes a projection input control fires.</param>
    private void BindTriggerNodes(
        ArchetypeGraph graph,
        ResolvedConfig resolvedConfig,
        string eventStreamId,
        GraphRuntime runtime,
        IReadOnlySet<string> controlBoundNodeIds)
    {
        foreach (GraphNode node in graph.Nodes)
        {
            NodeDescriptor? descriptor = _nodeRegistry.ResolveDescriptor(node.NodeType);
            if (descriptor is null || !descriptor.IsTrigger)
                continue;

            if (controlBoundNodeIds.Contains(node.NodeId))
                continue;

            string bindingKey = $"{node.NodeId}.{TriggerNode.Binding.Name}";
            if (!resolvedConfig.Values.TryGetValue(bindingKey, out object? resolvedValue)
                || resolvedValue is not TriggerRef triggerDefinitionRef
                || string.IsNullOrEmpty(triggerDefinitionRef.PoolEntryId))
            {
                _logger.LogWarning(
                    "Trigger node {NodeId} has no trigger definition binding; nothing will fire it",
                    node.NodeId);
                continue;
            }

            _triggerRouter.Bind(
                triggerDefinitionRef.PoolEntryId,
                eventStreamId,
                runtime,
                node.NodeId);
        }
    }

    /// <summary>A stream's runtime, the archetype it was built from, and its bus subscription.</summary>
    /// <remarks>
    /// The archetype travels with the runtime because its control trigger bindings resolve control ids to node
    /// ids for that runtime. Reading the archetype again on a later fire could pair a changed archetype's
    /// bindings with a runtime built from the old graph, so the archetype a runtime was built from is the one
    /// kept.
    /// The subscription is held so releasing the runtime releases the subscription with it. A dropped
    /// subscription would leave the dead runtime subscribed to the stream's bus.
    /// </remarks>
    private sealed record StreamRuntime(
        GraphRuntime Runtime,
        Archetype Archetype,
        IDisposable Subscription,
        IDisposable ConfigSubscription);

    /// <summary>The outcome of resolving a stream's effective config.</summary>
    /// <remarks>
    /// An expected failure is a typed value, not an exception, and it carries the config issues that ended the
    /// chain so the caller can log what the user has to fix rather than a category.
    /// </remarks>
    private sealed record StreamConfigResolution
    {
        /// <summary>The resolved config.</summary>
        /// <value>Null when the chain failed.</value>
        public ResolvedConfig? Config { get; }

        /// <summary>The ids of the nodes a projection input control fires.</summary>
        /// <value>Empty when no control claims a node, or when the chain failed.</value>
        public IReadOnlySet<string> ControlBoundNodeIds { get; }

        /// <summary>The issues that ended the chain.</summary>
        /// <value>Empty when the config resolved. Never null.</value>
        public IReadOnlyList<ConfigIssue> Issues { get; }

        /// <summary>The reason the chain failed.</summary>
        /// <value>Null when the config resolved.</value>
        public string? Error { get; }

        /// <summary>Whether the chain produced a resolved config.</summary>
        public bool IsResolved => Config is not null;

        private StreamConfigResolution(
            ResolvedConfig? config,
            IReadOnlySet<string> controlBoundNodeIds,
            IReadOnlyList<ConfigIssue> issues,
            string? error)
        {
            Config = config;
            ControlBoundNodeIds = controlBoundNodeIds;
            Issues = issues;
            Error = error;
        }

        /// <summary>Creates the result for a config that resolved.</summary>
        /// <param name="surface">The surface the config was resolved against.</param>
        /// <param name="config">The resolved config.</param>
        /// <returns>A resolved result. Never null.</returns>
        public static StreamConfigResolution Resolved(ConfigSurface surface, ResolvedConfig config)
        {
            // The nodes a control fires are the ones the extractor claimed, so both paths
            // read one rule: a trigger node has one binding.
            IReadOnlySet<string> controlBoundNodeIds = surface.Inputs
                .Where(input => input.ControlBinding is not null)
                .Select(input => input.NodeId)
                .ToHashSet();

            return new StreamConfigResolution(config, controlBoundNodeIds, [], null);
        }

        /// <summary>Creates the result for a chain that reported issues.</summary>
        /// <param name="error">Reason the chain failed.</param>
        /// <param name="issues">The issues that ended it.</param>
        /// <returns>An unresolved result. Never null.</returns>
        public static StreamConfigResolution Failed(string error, IReadOnlyList<ConfigIssue> issues) =>
            new(null, new HashSet<string>(), issues, error);
    }
}
