using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;
using Spondere.Client.Configuration;
using Spondere.Client.Events;
using Spondere.Client.Triggers;
using Spondere.Config;
using Spondere.Core.Config;
using Spondere.Core.Content;
using Spondere.Core.Events;
using Spondere.Core.Graphs;
using Spondere.Core.Persistence;
using Spondere.Engine.Registries;
using Spondere.Engine.Runtime;
using Spondere.Engine.Validation;

namespace Spondere.Client.Services;

// Runtime lifecycle owner. Singleton: one instance manages all stream
// runtimes, keyed by EventStreamId. Builds GraphRuntime from an instance's
// archetype (fetch, verify hash, resolve config), wires content stream
// creation to ProjectionService, exposes trigger invocation and stop.
//
// The UI never touches GraphRuntime, TriggerRouter, or the registries
// directly - RunService is the only seam. Same pattern as ProjectionService
// and EntityService: public class, internal constructor, DI-registered.
//
// The infrastructure registries (NodeRegistry, CapabilityRegistry, TypeRegistry,
// TriggerRouter) are composed in AddSpondereClient and injected here. RunService
// does not own or populate them - it consumes them.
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
    private readonly ILogger<RunService> _logger;
    private readonly ILoggerFactory _loggerFactory;

    // Per-stream runtime state. Keyed by EventStreamId.
    private readonly Dictionary<string, GraphRuntime> _runtimes = [];

    // Latest run-lifecycle status per stream, keyed by EventStreamId. The
    // authoritative snapshot the browser seeds from on connect (GetStreamStatuses).
    // Concurrent: written from bus notification threads, read from hub threads.
    private readonly ConcurrentDictionary<string, string> _streamStatuses = [];

    // Fires on every run-lifecycle transition for a stream (streamId, status).
    // Consumed by RunNotifier -> global scope push (D-UI-045). The status
    // vocabulary matches the projection's run_status slot (Running/Completed/
    // Aborted) so roster and viewport agree on names.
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
        _loggerFactory = loggerFactory;
        _logger = logger;
    }

    // Build and start a runtime for a stream. Fetches the instance +
    // archetype, verifies the graph hash, resolves config, constructs
    // GraphRuntime, wires content stream -> projection, inits, binds trigger.
    public async Task<RunStartResult> StartRunAsync(
        string eventStreamId,
        string instanceId,
        CancellationToken cancellationToken)
    {
        if (_runtimes.ContainsKey(eventStreamId))
            return RunStartResult.AlreadyRunning;

        // Fetch instance + archetype from server.
        Instance? instance = await _entityService.ReadInstanceAsync(instanceId, cancellationToken);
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

        // Extract config surface + resolve config.
        ExtractionOutcome extraction = ConfigSurfaceExtractor.Extract(
            validatedGraph.ArchetypeGraph, _nodeRegistry, _typeRegistry);
        if (extraction.HasIssues)
        {
            _logger.LogError("Config surface extraction failed for archetype {ArchetypeId}", archetype.Id);
            return RunStartResult.Failed("Config surface extraction failed");
        }

        ConfigValidationReport configReport = ConfigValidator.Validate(extraction.Surface, instance.Profile);
        if (configReport.HasIssues)
        {
            _logger.LogError("Config validation failed for instance {InstanceId}", instance.Id);
            return RunStartResult.Failed("Config validation failed");
        }

        // Build pool context from profile model ref (alpha: one model, local pool).
        PoolContext poolContext = BuildPoolContext(instance.Profile, extraction.Surface);

        ConfigResolver resolver = new(_typeRegistry);
        ResolutionResult resolution = await resolver.ResolveAsync(
            extraction.Surface, instance.Profile, poolContext, cancellationToken);
        if (resolution.HasIssues)
        {
            _logger.LogError("Config resolution failed for instance {InstanceId}", instance.Id);
            return RunStartResult.Failed("Config resolution failed");
        }

        // Build runtime.
        IEventBus bus = _busRegistry.GetOrCreate(eventStreamId);

        GraphRuntime runtime = new(bus, _loggerFactory, validatedGraph, _nodeRegistry, _capabilityRegistry, _contentStore, resolution.Config);

        // Wire content stream creation -> projection (step 6 seam).
        runtime.ContentStreamCreated += contentStream =>
            _projectionService.OnContentStreamCreated(eventStreamId, contentStream);

        runtime.Init();

        // Bind trigger: the trigger node is the graph node with zero input
        // ports (D-GE-044: trigger nodes are output-only shells). System
        // triggers auto-bind to their stream (D-GE-041). For alpha, the
        // manual trigger auto-binds to the single trigger node.
        // TODO: instance-config trigger binding for user-defined triggers (triggers.md).
        // TODO: redesign TriggerRouter for proper scoped routing (ENTRY-074).
        string triggerNodeId = FindTriggerNode(validatedGraph.ArchetypeGraph, _nodeRegistry);
        string triggerKey = $"demo.manual:{eventStreamId}";
        _triggerRouter.Bind(triggerKey, runtime, triggerNodeId);

        _runtimes[eventStreamId] = runtime;

        // Observe run lifecycle on the stream's bus and forward transitions to
        // the UI. The bus is authoritative - the runtime writes its own
        // RunStarted/RunCompleted/RunAborted through it (D-ES-025). The
        // subscription lives for the runtime's lifetime; the bus owns it.
        bus.Subscribe(RaiseRunStateChanged);

        _logger.LogInformation("Runtime started for stream {EventStreamId}", eventStreamId);

        return RunStartResult.Started;
    }

    // Invoke the trigger with the user's text as payload.
    public RunInvokeResult InvokeTrigger(string eventStreamId, string? payload)
    {
        if (!_runtimes.ContainsKey(eventStreamId))
            return RunInvokeResult.NotRunning;

        string triggerKey = $"demo.manual:{eventStreamId}";
        _triggerRouter.InvokeTrigger(triggerKey, payload);
        return RunInvokeResult.Invoked;
    }

    // Stop the active run for a stream.
    public void StopRun(string eventStreamId, string? reason = null)
    {
        if (!_runtimes.TryGetValue(eventStreamId, out GraphRuntime? runtime))
            return;

        runtime.RequestStopRun(reason);
    }

    public bool IsRunning(string eventStreamId)
        => _runtimes.ContainsKey(eventStreamId);

    // Maps a bus event to a run-lifecycle status, or null for unrelated events.
    // Vocabulary matches the projection's run_status slot (ChatProjectionDefinition).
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

    // Snapshot of the latest run status per stream. The browser seeds its
    // status map from this on connect (RosterHub.GetStreamStatuses) so a
    // refresh or reconnect reflects runs already in flight.
    public IReadOnlyDictionary<string, string> GetStreamStatuses()
        => new Dictionary<string, string>(_streamStatuses);

    // Alpha: build PoolContext from the profile's model ref.
    // One model, local pool. No server pool API needed yet.
    // Uses the config surface to find the ModelRef-typed input, then
    // materializes the profile value (JsonElement from server round-trip)
    // to ModelRef the same way ConfigResolver does.
    // Find the trigger node in the graph: the node whose descriptor declares
    // zero input ports (D-GE-044: trigger nodes are output-only shells).
    // Alpha: one trigger node per graph. Multiple trigger nodes is future.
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
            "Every graph must have at least one trigger node for external invocation (D-GE-053).");
    }

    private static PoolContext BuildPoolContext(Profile profile, ConfigSurface surface)
    {
        string modelId = "default";

        // Find the config input whose CLR type is ModelRef.
        foreach (ConfigInput input in surface.Inputs)
        {
            if (input.TypeDefinition.ClrType != typeof(ModelRef))
                continue;

            if (!profile.Values.TryGetValue(input.Key, out ConfigEntry? entry))
                continue;

            object value = entry.Value;

            // Materialize JsonElement (from server JSON round-trip) to ModelRef.
            if (value is JsonElement element)
                value = JsonSerializer.Deserialize(element.GetRawText(), typeof(ModelRef), SpondereJson.Options)!;

            if (value is ModelRef modelRef)
            {
                modelId = modelRef.ModelId;
                break;
            }
        }

        return new PoolContext
        {
            PoolType = PoolType.Local,
            Entries = [new PoolEntry { Id = modelId }]
        };
    }
}
