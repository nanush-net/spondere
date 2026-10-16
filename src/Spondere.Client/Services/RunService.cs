using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;
using Spondere.Client.Configuration;
using Spondere.Client.Events;
using Spondere.Client.Triggers;
using Spondere.Config;
using Spondere.Core.Config;
using Spondere.Core.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Core.Events;
using Spondere.Core.Graphs;
using Spondere.Engine.Registries;
using Spondere.Engine.Runtime;
using Spondere.Engine.Validation;

namespace Spondere.Client.Services;

/// <summary>Owns the runtime lifecycle of every stream.</summary>
/// <remarks>
/// One instance manages all stream runtimes, keyed by stream id. Starting a run builds the runtime from the
/// instance's archetype: fetch, verify the graph hash, extract the config surface, reconstruct the effective
/// profile, validate, resolve, then construct and initialize the runtime and bind its trigger.
/// The service is the only seam the UI has onto the runtime, the trigger router, and the registries. The
/// registries are composed at the composition root and injected here; the service consumes them rather than
/// owning them.
/// </remarks>
public sealed class RunService
{
    private readonly EntityService _entityService;
    private readonly EventBusRegistry _busRegistry;
    private readonly IContentStore _contentStore;
    private readonly ProjectionService _projectionService;
    private readonly NodeRegistry _nodeRegistry;
    private readonly CapabilityRegistry _capabilityRegistry;
    private readonly TypeRegistry _typeRegistry;
    private readonly TriggerRouter _triggerRouter;
    private readonly PoolService _poolService;
    private readonly StreamConfigService _streamConfigService;
    private readonly ILogger<RunService> _logger;
    private readonly ILoggerFactory _loggerFactory;

    private readonly Dictionary<string, GraphRuntime> _runtimes = [];

    private readonly ConcurrentDictionary<string, string> _streamStatuses = [];

    /// <summary>Raised on every run lifecycle transition for a stream.</summary>
    /// <remarks>Carries the stream id and the new status. The status vocabulary matches the projection's run status, so the roster and the viewport agree on the names.</remarks>
    public event Action<string, string>? RunStateChanged;

    internal RunService(
        EntityService entityService,
        EventBusRegistry busRegistry,
        IContentStore contentStore,
        ProjectionService projectionService,
        NodeRegistry nodeRegistry,
        CapabilityRegistry capabilityRegistry,
        TypeRegistry typeRegistry,
        TriggerRouter triggerRouter,
        PoolService poolService,
        StreamConfigService streamConfigService,
        ILoggerFactory loggerFactory,
        ILogger<RunService> logger)
    {
        _entityService = entityService;
        _busRegistry = busRegistry;
        _contentStore = contentStore;
        _projectionService = projectionService;
        _nodeRegistry = nodeRegistry;
        _capabilityRegistry = capabilityRegistry;
        _typeRegistry = typeRegistry;
        _triggerRouter = triggerRouter;
        _poolService = poolService;
        _streamConfigService = streamConfigService;
        _loggerFactory = loggerFactory;
        _logger = logger;
    }

    /// <summary>Builds and starts a stream's runtime.</summary>
    /// <remarks>
    /// A stream that already has a runtime is refused rather than started twice.
    /// The effective profile is the instance's profile with the stream's recorded config overrides applied, so a
    /// stream override never mutates the instance. The pool context comes from the local pool store, and the
    /// profile's model reference is validated against it.
    /// The trigger node is the graph node whose descriptor declares no input port. It auto-binds to the stream,
    /// because only a manual trigger is available. Binding a user-defined trigger through instance config, and
    /// scoped routing for several triggers, are not built.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream to run on.</param>
    /// <param name="instanceId">Id of the instance to run.</param>
    /// <param name="cancellationToken">Cancels the reads and the resolution.</param>
    /// <returns>The start result. A failure carries its reason. Never null.</returns>
    public async Task<RunStartResult> StartRunAsync(
        string eventStreamId,
        string instanceId,
        CancellationToken cancellationToken)
    {
        if (_runtimes.ContainsKey(eventStreamId))
            return RunStartResult.AlreadyRunning;

        Instance? instance = await _entityService.GetInstanceAsync(instanceId, cancellationToken);
        if (instance is null)
            return RunStartResult.Failed($"Instance {instanceId} not found");

        Archetype? archetype = await _entityService.GetArchetypeAsync(instance.ArchetypeRef, cancellationToken);
        if (archetype is null)
            return RunStartResult.Failed($"Archetype {instance.ArchetypeRef} not found");

        ValidationOutcome hashOutcome = GraphValidator.VerifyGraphHash(archetype.Graph, _nodeRegistry);
        if (hashOutcome.Graph is null)
        {
            _logger.LogError("Graph hash verification failed for archetype {ArchetypeId}", archetype.Id);
            return RunStartResult.Failed("Graph hash verification failed");
        }

        ValidatedGraph validatedGraph = hashOutcome.Graph;

        ExtractionOutcome extraction = ConfigSurfaceExtractor.Extract(
            validatedGraph.ArchetypeGraph, _nodeRegistry, _typeRegistry);
        if (extraction.HasIssues)
        {
            _logger.LogError("Config surface extraction failed for archetype {ArchetypeId}", archetype.Id);
            return RunStartResult.Failed("Config surface extraction failed");
        }

        Profile effectiveProfile = await _streamConfigService.ReconstructEffectiveProfileAsync(
            eventStreamId, instance.Profile, cancellationToken);

        ConfigValidationReport configReport = ConfigValidator.Validate(extraction.Surface, effectiveProfile);
        if (configReport.HasIssues)
        {
            _logger.LogError("Config validation failed for instance {InstanceId}", instance.Id);
            return RunStartResult.Failed("Config validation failed");
        }

        IReadOnlyList<PoolEntry> modelEntries = await _poolService.GetPoolEntriesAsync("spondere.models", cancellationToken);
        PoolContext poolContext = new()
        {
            PoolType = PoolType.Local,
            Entries = modelEntries
        };

        ConfigResolver resolver = new(_typeRegistry);
        ResolutionResult resolution = await resolver.ResolveAsync(
            extraction.Surface, effectiveProfile, poolContext, cancellationToken);
        if (resolution.HasIssues)
        {
            _logger.LogError("Config resolution failed for instance {InstanceId}", instance.Id);
            return RunStartResult.Failed("Config resolution failed");
        }

        IEventBus bus = _busRegistry.GetOrCreate(eventStreamId);

        GraphRuntime runtime = new(bus, _loggerFactory, validatedGraph, _nodeRegistry, _capabilityRegistry, _contentStore, eventStreamId, resolution.Config);

        runtime.ContentStreamCreated += contentStream =>
            _projectionService.OnContentStreamCreated(eventStreamId, contentStream);

        runtime.Init();

        string triggerNodeId = FindTriggerNode(validatedGraph.ArchetypeGraph, _nodeRegistry);
        string triggerKey = $"demo.manual:{eventStreamId}";
        _triggerRouter.Bind(triggerKey, runtime, triggerNodeId);

        _runtimes[eventStreamId] = runtime;

        bus.Subscribe(RaiseRunStateChanged);

        _logger.LogInformation("Runtime started for stream {EventStreamId}", eventStreamId);

        return RunStartResult.Started;
    }

    /// <summary>Invokes the stream's trigger with a payload.</summary>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <param name="payload">Payload for the trigger, or null.</param>
    /// <returns>An invoked result, or a not-running result when the stream has no runtime.</returns>
    public RunInvokeResult InvokeTrigger(string eventStreamId, string? payload)
    {
        if (!_runtimes.ContainsKey(eventStreamId))
            return RunInvokeResult.NotRunning;

        string triggerKey = $"demo.manual:{eventStreamId}";
        _triggerRouter.InvokeTrigger(triggerKey, payload);
        return RunInvokeResult.Invoked;
    }

    /// <summary>Stops a stream's run.</summary>
    /// <remarks>Does nothing when the stream has no runtime.</remarks>
    /// <param name="eventStreamId">Id of the stream to stop.</param>
    /// <param name="reason">Reason for the stop, or null.</param>
    public void StopRun(string eventStreamId, string? reason = null)
    {
        if (!_runtimes.TryGetValue(eventStreamId, out GraphRuntime? runtime))
            return;

        runtime.RequestStopRun(reason);
    }

    /// <summary>Reports whether a stream has a runtime.</summary>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <returns>True when the stream has a runtime; false otherwise.</returns>
    public bool IsRunning(string eventStreamId)
        => _runtimes.ContainsKey(eventStreamId);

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

    private void RaiseRunStateChanged(string eventStreamId, EventEnvelope envelope)
    {
        string? status = RunStatusOf(envelope.Type);
        if (status is null)
            return;

        _streamStatuses[eventStreamId] = status;
        RunStateChanged?.Invoke(eventStreamId, status);
    }

    /// <summary>Gets the latest run status per stream.</summary>
    /// <remarks>The browser seeds its status map from this on connect, so a refresh or a reconnect reflects the runs already in flight.</remarks>
    /// <returns>The status per stream id. Empty when no run has reported a status. Never null.</returns>
    public IReadOnlyDictionary<string, string> GetStreamStatuses()
        => new Dictionary<string, string>(_streamStatuses);

    /// <summary>Finds a graph's trigger node.</summary>
    /// <remarks>A trigger node is an output-only shell, so it declares no input port. One trigger node per graph is supported.</remarks>
    /// <param name="graph">The graph to search.</param>
    /// <param name="nodeRegistry">Registry the node types resolve against.</param>
    /// <returns>The trigger node's id. Never null.</returns>
    /// <exception cref="InvalidOperationException">No node in the graph declares zero input ports, so the graph cannot be invoked externally.</exception>
    private static string FindTriggerNode(ArchetypeGraph graph, NodeRegistry nodeRegistry)
    {
        foreach (GraphNode node in graph.Nodes)
        {
            NodeDescriptor? descriptor = nodeRegistry.ResolveDescriptor(node.NodeType);
            if (descriptor is not null && descriptor.InputPorts.Count == 0)
                return node.NodeId;
        }

        throw new InvalidOperationException(
            "Graph has no trigger node (no node with zero input ports). " +
            "Every graph must have at least one trigger node for external invocation.");
    }
}
