using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Tools;
using Spondere.Client.Config;
using Spondere.Core;
using Spondere.Core.Content;
using Spondere.Abstractions.Events;
using Spondere.Client.Engine.Validation;
using Spondere.Client.Registries;
using Spondere.Core.Events;
using Spondere.Core.Graphs;

namespace Spondere.Client.Engine.Runtime;

/// <summary>Runs a validated graph: starts nodes as their inputs arrive and delivers their outputs along the graph's edges.</summary>
/// <remarks>
/// One runtime drives one graph on one stream. A node starts once every input port is satisfied or a trigger
/// fires, and the run completes when no node is left running. The runtime emits the run's own start, abort,
/// and completion events.
/// A trigger that arrives while the run is completing is queued and replayed after the run is released.
/// </remarks>
internal sealed class GraphRuntime : IDisposable
{
    private bool _disposed;

    private readonly IEventSink _eventSink;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<GraphRuntime> _logger;
    private readonly NodeBinder _nodeBinder;
    private readonly IReadOnlyList<GraphNode> _nodes;
    private readonly IReadOnlyList<GraphEdge> _edges;
    private readonly IContentStore? _contentStore;
    private readonly string _eventStreamId;
    private readonly string _graphHash;

    /// <summary>The config the runtime resolves node inputs from.</summary>
    /// <remarks>
    /// Volatile because a config push writes it on the bus thread while a node start reads it on whichever thread
    /// satisfied the port.
    /// </remarks>
    private volatile ConfigValues? _resolvedConfig;

    /// <summary>The loop entries enclosing each node, keyed by node id.</summary>
    /// <remarks>
    /// Answers "which loops does this node sit inside?" - the question the loop context snapshot asks at node
    /// start. Copied from the validated graph, so the runtime consumes validation's computation and infers no
    /// loop structure itself.
    /// </remarks>
    private readonly IReadOnlyDictionary<string, IReadOnlyList<string>> _loopEntryIdsByNodeId;

    /// <summary>The node ids that are loop entries.</summary>
    /// <remarks>
    /// Answers "is this node itself a loop entry?" - the question that decides whether a node start begins a
    /// new iteration. Flattened from <see cref="_loopEntryIdsByNodeId"/> at init, so it holds no fact the lookup
    /// does not already carry. A set rather than a node-type test, so the runtime names no loop type.
    /// </remarks>
    private readonly HashSet<string> _loopEntryNodeIds = [];

    /// <summary>The iteration count per loop entry node id, for the current run.</summary>
    /// <remarks>
    /// Each entry counts its own firings, so nested loops count independently. Cleared with the run state, since
    /// the count is bookkeeping for one run and never travels on the wire or into a node.
    /// The count is zero-based: an entry that has not started yet has no entry in this map, and its first start
    /// records zero.
    /// </remarks>
    private readonly ConcurrentDictionary<string, int> _loopIterations = [];

    /// <summary>The node ids of the pre-terminal completion triggers.</summary>
    /// <remarks>Fired after regular work completes and before the completion terminal event; empty when the graph has none.</remarks>
    private IReadOnlySet<string> _preRunCompletedTriggerNodeIds = new HashSet<string>();

    /// <summary>The node ids of the pre-terminal abort triggers.</summary>
    /// <remarks>Fired after regular work completes and before the abort terminal event; empty when the graph has none.</remarks>
    private IReadOnlySet<string> _preRunAbortedTriggerNodeIds = new HashSet<string>();

    private Dictionary<string, NodeInputState> _nodeInputStates = [];
    private Dictionary<string, InputBuffer> _buffers = [];
    private Dictionary<string, List<InputBuffer>> _buffersByNode = [];
    private Dictionary<string, List<GraphEdge>> _edgesBySource = [];
    private GraphRunState? _run;
    private readonly Queue<(string NodeId, object? Payload, string? TriggerKey)> _pendingTriggers = new();
    /// <summary>The payload per trigger node id, for the trigger about to fire.</summary>
    /// <remarks>
    /// Written when a trigger is invoked, on whichever thread invokes it, and removed when the node starts on
    /// whichever thread satisfied its port. Concurrent, because those are not the same thread.
    /// </remarks>
    private readonly ConcurrentDictionary<string, object?> _triggerPayloads = [];

    /// <summary>The semantic key per trigger node id, for the trigger about to fire.</summary>
    /// <remarks>Concurrent for the same reason as <see cref="_triggerPayloads"/>.</remarks>
    private readonly ConcurrentDictionary<string, string?> _triggerKeys = [];
    private NodeCapabilityProviders? _capabilityProviders;

    /// <summary>The ids of the pre-terminal abort trigger nodes, as registered by the owner.</summary>
    /// <remarks>Empty when the graph has none. The set is owned by the runtime; treat it as read-only.</remarks>
    internal IReadOnlySet<string> PreRunAbortedTriggerNodeIds => _preRunAbortedTriggerNodeIds;

    /// <summary>The task that completes when the current run finishes.</summary>
    /// <value>Null when no run has started.</value>
    internal Task? RunCompletion => _run?.Completion.Task;

    /// <summary>Raised when a node's content stream is created.</summary>
    /// <remarks>Carries the node's loop context so projections can key live rows by loop iteration. Null outside every loop.</remarks>
    internal event Action<IContentStream, IReadOnlyList<LoopContextEntry>?>? ContentStreamCreated;

    internal GraphRuntime(
        IEventSink eventSink,
        ILoggerFactory loggerFactory,
        IValidatedGraph graph,
        NodeRegistry nodeRegistry,
        NodeCapabilityRegistry nodeCapabilityRegistry,
        IContentStore? contentStore,
        string eventStreamId,
        ConfigValues? resolvedConfig = null)
    {
        _eventSink = eventSink;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<GraphRuntime>();
        _nodes = graph.Nodes;
        _edges = graph.Edges;
        _graphHash = graph.GraphHash;
        _loopEntryIdsByNodeId = graph.LoopEntryIdsByNodeId;
        _contentStore = contentStore;
        _eventStreamId = eventStreamId;
        _resolvedConfig = resolvedConfig;
        _nodeBinder = new NodeBinder(eventSink, loggerFactory, _nodes, _edges, nodeRegistry, nodeCapabilityRegistry);
    }

    /// <summary>Replaces the config the runtime resolves node inputs from.</summary>
    /// <remarks>
    /// A run in flight mixes configs by design: a node that already started keeps the context it started with, and a
    /// node that starts after the swap reads the new config.
    /// </remarks>
    /// <param name="configValues">The config the next node start resolves from. Never null.</param>
    internal void UpdateResolvedConfigValues(ConfigValues configValues) => _resolvedConfig = configValues;

    /// <summary>Prepares the runtime to run its graph.</summary>
    /// <remarks>
    /// Binds every node, builds the per-node input state and the per-port buffers, indexes the edges by source
    /// node, and flattens the loop entry ids out of the validated graph's loop membership.
    /// </remarks>
    /// <exception cref="InvalidOperationException">A node type is not registered, or a capability a node requires has no registered provider.</exception>
    internal void Init()
    {
        _nodeBinder.Bind();

        _nodeInputStates = CreateNodeInputStates();

        foreach (NodeInputState state in _nodeInputStates.Values)
            state.Satisfied = OnNodeSatisfied;

        _buffers = CreateBuffers();
        _buffersByNode = [];
        foreach (GraphNode node in _nodes)
            _buffersByNode[node.NodeId] = [];
        foreach (InputBuffer buffer in _buffers.Values)
            _buffersByNode[buffer.NodeId].Add(buffer);

        foreach (InputBuffer buffer in _buffers.Values)
            buffer.Satisfied = (nodeId, portName) => _nodeInputStates[nodeId].OnBufferSatisfied(portName);

        _edgesBySource = _edges
            .GroupBy(e => e.SourceNodeId)
            .ToDictionary(g => g.Key, g => g.ToList());

        _loopEntryNodeIds.Clear();
        foreach (IReadOnlyList<string> entryNodeIds in _loopEntryIdsByNodeId.Values)
            _loopEntryNodeIds.UnionWith(entryNodeIds);
    }

    /// <summary>Invokes a trigger node.</summary>
    /// <remarks>
    /// The run is started before the trigger fires, so the callback always reaches a live run. A trigger that
    /// arrives while the run is completing is queued and replayed once the run is released.
    /// </remarks>
    /// <param name="nodeId">Id of the trigger node to invoke.</param>
    /// <param name="payload">Payload for the trigger, or null.</param>
    /// <param name="triggerKey">Semantic key of the trigger activation, or null.</param>
    /// <param name="suppressPreTerminalTriggers">True to start the run with its pre-terminal phase suppressed. Applies only when this call starts the run; an in-flight run keeps its own suppression.</param>
    internal void InvokeTriggerNode(string nodeId, object? payload = null, string? triggerKey = null, bool suppressPreTerminalTriggers = false)
    {
        _triggerPayloads[nodeId] = payload;
        _triggerKeys[nodeId] = triggerKey;

        if (_run is { Phase: RunPhase.Completing })
        {
            _pendingTriggers.Enqueue((nodeId, payload, triggerKey));
            return;
        }

        if (_run is null)
            StartRun(suppressPreTerminalTriggers);

        _nodeInputStates[nodeId].FireTrigger();
    }

    private void StartRun(bool suppressPreTerminalTriggers = false)
    {
        GraphRunState run = new(Guid.NewGuid(), _eventStreamId, suppressPreTerminalTriggers, CollectProvidedTools());
        _capabilityProviders = new NodeCapabilityProviders(run, _nodeBinder);
        _run = run;
        _ = RunUntilCompletedAsync(run);
    }

    /// <summary>Collects the tool declarations the graph's nodes provide.</summary>
    /// <remarks>A node provides a tool by presence in the graph; the runtime collects the declarations once per run. Duplicate declarations of the same tool name are kept; the tool list provider resolves them by name.</remarks>
    private IReadOnlyList<ProvidedToolDeclaration> CollectProvidedTools() =>
        _nodeBinder.DescriptorsByNode.Values
            .Where(descriptor => descriptor.ProvidedTools is { Count: > 0 })
            .SelectMany(descriptor => descriptor.ProvidedTools!)
            .ToList();

    /// <summary>Stops the current run.</summary>
    /// <param name="reason">Reason for the stop, or null.</param>
    /// <exception cref="InvalidOperationException">No run is active.</exception>
    internal void RequestStopRun(string? reason)
    {
        if (_run is null)
            throw new InvalidOperationException("No active run to stop.");

        _run.RequestStop(reason);
    }

    /// <summary>Reports whether a run is in flight.</summary>
    /// <value>True between a run starting and its completion event; false when the runtime is idle.</value>
    internal bool HasActiveRun => _run is not null;

    /// <summary>Registers the pre-terminal trigger nodes the runtime fires before the terminal event.</summary>
    /// <remarks>
    /// The ids are collected by the caller from the graph's node types; the runtime names no node type. An empty
    /// set disables the pre-terminal phase for that terminal kind, leaving the lifecycle unchanged.
    /// </remarks>
    /// <param name="completedNodeIds">Ids of the nodes to fire before the completion terminal event.</param>
    /// <param name="abortedNodeIds">Ids of the nodes to fire before the abort terminal event.</param>
    internal void RegisterPreTerminalTriggerNodeIds(IReadOnlySet<string> completedNodeIds, IReadOnlySet<string> abortedNodeIds)
    {
        _preRunCompletedTriggerNodeIds = completedNodeIds;
        _preRunAbortedTriggerNodeIds = abortedNodeIds;
    }

    /// <summary>Releases the runtime's bound nodes, buffers, and run state.</summary>
    /// <remarks>
    /// A disposed runtime is never restarted: its node bindings and per-port buffers are gone, and it holds no
    /// run. Disposing while a run is in flight abandons that run without emitting its completion event, so the
    /// caller stops the run first when one is in flight.
    /// The stream's event bus subscription is not held here; the owner that subscribed disposes it.
    /// </remarks>
    public void Dispose()
    {
        if (_disposed)
            return;

        ContentStreamCreated = null;

        _nodeInputStates = [];
        _buffers = [];
        _buffersByNode = [];
        _edgesBySource = [];
        _triggerPayloads.Clear();
        _triggerKeys.Clear();
        _pendingTriggers.Clear();
        _loopIterations.Clear();
        _loopEntryNodeIds.Clear();
        _run?.Dispose();
        _run = null;

        _disposed = true;
    }

    /// <summary>Invokes every node in the set, synchronously, before the run's work gate is awaited.</summary>
    /// <remarks>Invocation admits work synchronously, so every pre-terminal node is admitted before any of their tasks is scheduled, exactly like any other trigger firing.</remarks>
    private void FirePreTerminalTriggers(IReadOnlySet<string> nodeIds)
    {
        foreach (string nodeId in nodeIds)
            InvokeTriggerNode(nodeId);
    }

    private void OnNodeSatisfied(string nodeId)
    {
        if (_run is not { } run || !run.TryAcceptWork())
            return;

        try
        {
            StartNode(_nodeBinder.NodesById[nodeId], run);
        }
        catch
        {
            if (run.TryReleaseWork())
                run.MarkWorkCompleted();

            throw;
        }
    }

    private void StartNode(GraphNode node, GraphRunState run)
    {
        _logger.LogInformation("Started node {NodeId} ({NodeType})", node.NodeId, node.NodeType);

        if (_loopEntryNodeIds.Contains(node.NodeId))
            _loopIterations.AddOrUpdate(node.NodeId, 0, (_, iteration) => iteration + 1);

        NodeContext context = CreateNodeContext(node, run);
        _triggerPayloads.TryRemove(node.NodeId, out _);
        _triggerKeys.TryRemove(node.NodeId, out _);

        _nodeInputStates[node.NodeId].Reset();

        IContentStream? contentStream = context.GetCapability<IContentStream>();
        if (contentStream is not null)
            ContentStreamCreated?.Invoke(contentStream, context.LoopContext);

        _ = ExecuteNodeAsync(node, run, context);
    }

    private async Task RunUntilCompletedAsync(GraphRunState run)
    {
        try
        {
            await EmitRunEventAsync(run.RunId, StructuralEventTypes.RunStarted, run.CancellationToken, new { graph_hash = _graphHash });
            await run.WorkCompleted.Task;

            // Regular work done. Fire the pre-terminal triggers for the terminal kind this run is heading
            // toward, then wait for their downstream before the terminal event. The nodes emit their own
            // semantic events; the engine emits none of its own for this phase. A cleanup run skips this
            // phase, so cleanup cannot trigger more cleanup.
            if (!run.SuppressPreTerminalTriggers)
            {
                if (run.Stopped && _preRunAbortedTriggerNodeIds.Count > 0)
                {
                    run.ReArmWorkCompleted();
                    FirePreTerminalTriggers(_preRunAbortedTriggerNodeIds);
                    await run.WorkCompleted.Task;
                }
                else if (!run.Stopped && _preRunCompletedTriggerNodeIds.Count > 0)
                {
                    run.ReArmWorkCompleted();
                    FirePreTerminalTriggers(_preRunCompletedTriggerNodeIds);
                    await run.WorkCompleted.Task;
                }
            }

            run.MarkCompleting();

            if (run.Stopped)
            {
                ResetRunState(resetPersistent: true);
                try
                {
                    await EmitRunEventAsync(run.RunId, StructuralEventTypes.RunAborted, CancellationToken.None, new { reason = run.StopReason })
                        .WaitAsync(TimeSpan.FromSeconds(1));
                }
                catch (TimeoutException)
                {
                    // Event sink hung during abort; run terminates anyway
                }
                ReleaseRun(run);
                return;
            }

            ResetRunState(resetPersistent: false);
            try
            {
                await EmitRunEventAsync(run.RunId, StructuralEventTypes.RunCompleted, run.CancellationToken)
                    .WaitAsync(TimeSpan.FromSeconds(1));
            }
            catch (TimeoutException)
            {
                // Event sink hung during completion; run terminates anyway
            }
            ReleaseRun(run);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Run {RunId} terminated unexpectedly", run.RunId);
            ReleaseRun(run);
        }
    }

    private void ReleaseRun(GraphRunState run)
    {
        _run = null;
        run.ResolveCompletion();
        run.Dispose();

        int count = _pendingTriggers.Count;
        for (int i = 0; i < count; i++)
        {
            (string nodeId, object? payload, string? triggerKey) = _pendingTriggers.Dequeue();
            InvokeTriggerNode(nodeId, payload, triggerKey);
        }
    }

    /// <summary>Builds the context a node starts with.</summary>
    /// <remarks>
    /// Input values come from the node's buffers first. A resolved config value then fills in any input the
    /// node did not receive on a port, so a port value takes precedence over config.
    /// A resolved value field is a non-port config value, so it reaches the node through <c>ValueFields</c>
    /// and never through <c>Inputs</c>.
    /// </remarks>
    /// <param name="node">The node about to start.</param>
    /// <param name="run">The active run.</param>
    /// <returns>The node's context. Never null.</returns>
    private NodeContext CreateNodeContext(GraphNode node, GraphRunState run)
    {
        NodeDescriptor descriptor = _nodeBinder.DescriptorsByNode[node.NodeId];
        HashSet<string> valueFieldNames = (descriptor.ValueFields ?? [])
            .Select(field => field.Name)
            .ToHashSet();

        Dictionary<string, IReadOnlyList<object?>> inputs = [];
        foreach (InputBuffer buffer in _buffersByNode[node.NodeId])
            inputs[buffer.PortName] = buffer.Consume();

        Dictionary<string, object> valueFields = [];

        // This is a volatile field read.
        ConfigValues? resolvedConfig = _resolvedConfig;

        if (resolvedConfig is not null)
        {
            string prefix = $"{node.NodeId}.";
            foreach (KeyValuePair<string, object> kvp in resolvedConfig.Values)
            {
                if (!kvp.Key.StartsWith(prefix))
                    continue;

                string inputName = kvp.Key[prefix.Length..]; // Grab everything after the prefix = the input name

                if (valueFieldNames.Contains(inputName))
                    valueFields[inputName] = kvp.Value;
                else if (!inputs.ContainsKey(inputName))
                    inputs[inputName] = [kvp.Value];
            }
        }

        // A value field the config did not supply falls back to the field's declared default. Unlike an input
        // port, a value field has no edge and no absent state: a node reads it directly, so a missing entry is
        // not something the node can handle. The default is always declared, so this is the floor the field's
        // documentation promises, and a value the author pinned on the graph is already resolved by now.
        foreach (ValueFieldDescriptor field in descriptor.ValueFields ?? [])
        {
            if (!valueFields.ContainsKey(field.Name))
                valueFields[field.Name] = field.Default!;
        }

        IReadOnlyList<LoopContextEntry>? loopContext = BuildLoopContext(node.NodeId);

        EventEmitter eventEmitter = new(_eventSink, _contentStore, run.RunId, node.NodeId, node.NodeType, loopContext);

        return new NodeContext(
            node.NodeId,
            _eventStreamId,
            inputs,
            valueFields,
            _triggerPayloads.GetValueOrDefault(node.NodeId),
            _triggerKeys.GetValueOrDefault(node.NodeId),
            loopContext,
            eventEmitter,
            _capabilityProviders!.ProvidersSnapshot(node));
    }

    /// <summary>Snapshots the iterations of the loops a node sits inside.</summary>
    /// <remarks>
    /// The snapshot is taken once per node start, so the node's own context and every event it emits report the
    /// same iterations even when the loop advances while the node runs.
    /// The lookup is graph-scoped, so a node can sit inside a loop whose entry has not started. Such an entry is
    /// left out rather than reported as zero: zero is a real iteration, and reporting it would claim the node ran
    /// a pass that never began. A node with no loop that has started reports no loop context at all.
    /// </remarks>
    /// <param name="nodeId">Id of the node about to start.</param>
    /// <returns>The enclosing loop iterations outermost first, or null when the node sits outside every loop, or inside no loop that has started.</returns>
    private IReadOnlyList<LoopContextEntry>? BuildLoopContext(string nodeId)
    {
        if (!_loopEntryIdsByNodeId.TryGetValue(nodeId, out IReadOnlyList<string>? entryNodeIds))
            return null;

        List<LoopContextEntry> loopContext = [];
        foreach (string entryNodeId in entryNodeIds)
        {
            if (_loopIterations.TryGetValue(entryNodeId, out int iteration))
                loopContext.Add(new LoopContextEntry(entryNodeId, iteration));
        }

        return loopContext.Count == 0 ? null : loopContext;
    }

    private async Task ExecuteNodeAsync(GraphNode node, GraphRunState run, NodeContext context)
    {
        try
        {
            NodeExecutionWrapper wrapper = new(_eventSink, run.RunId, _loggerFactory);

            // A stop cancels the run token, and the wrapper refuses to start on a cancelled token. The
            // pre-terminal phase exists to run after that stop, so its nodes run under a token no stop can cancel.
            CancellationToken nodeToken = run.InPreTerminalPhase ? CancellationToken.None : run.CancellationToken;

            NodeResult? result = await wrapper.ExecuteAsync(
                node,
                _nodeBinder.GetNodeImplementation(node.NodeId),
                context,
                nodeToken,
                run.WorkCompleted.Task);

            context.GetCapability<IContentStream>()?.Close();

            if (result is not null)
                DeliverOutputs(node, result);
        }
        finally
        {
            if (run.TryReleaseWork())
                run.MarkWorkCompleted();
        }
    }

    /// <summary>Clears the per-run state.</summary>
    /// <param name="resetPersistent">False keeps a persistent buffer's values across a completed run; true resets every buffer, as an abort does.</param>
    private void ResetRunState(bool resetPersistent)
    {
        foreach (InputBuffer buffer in _buffers.Values)
            buffer.Reset(includePersistent: !resetPersistent);

        foreach (NodeInputState state in _nodeInputStates.Values)
            state.Reset();

        _triggerPayloads.Clear();
        _triggerKeys.Clear();
        _loopIterations.Clear();
    }

    /// <summary>Delivers a completed node's outputs along its outgoing edges.</summary>
    /// <remarks>A failed node delivers nothing. An output the node did not set is skipped.</remarks>
    /// <param name="node">The node that completed.</param>
    /// <param name="result">The node's result.</param>
    private void DeliverOutputs(GraphNode node, NodeResult result)
    {
        if (result.Status != NodeStatus.Completed)
            return;

        if (!_edgesBySource.TryGetValue(node.NodeId, out List<GraphEdge>? outEdges))
            return;

        foreach (GraphEdge edge in outEdges)
        {
            if (!result.Outputs.TryGetValue(edge.SourcePort, out object? value))
                continue;

            InputBuffer buffer = _buffers[$"{edge.TargetNodeId}.{edge.TargetPort}"];
            buffer.Append(node.NodeId, (value, edge.Order));
        }
    }

    private Dictionary<string, NodeInputState> CreateNodeInputStates()
    {
        Dictionary<string, NodeInputState> states = new();

        foreach (GraphNode node in _nodes)
        {
            List<string> inputPorts = _edges
                .Where(e => e.TargetNodeId == node.NodeId)
                .Select(e => e.TargetPort)
                .Distinct()
                .ToList();

            states[node.NodeId] = new NodeInputState(node.NodeId, inputPorts);
        }

        return states;
    }

    private Dictionary<string, InputBuffer> CreateBuffers()
    {
        Dictionary<string, InputBuffer> buffers = new();

        foreach (GraphEdge edge in _edges)
        {
            string bufferKey = $"{edge.TargetNodeId}.{edge.TargetPort}";
            if (buffers.ContainsKey(bufferKey))
                continue;

            PortDescriptor portDescriptor = _nodeBinder.DescriptorsByNode[edge.TargetNodeId].InputPorts
                .First(p => p.Name == edge.TargetPort);

            int connectedSourceCount = _edges
                .Where(e => e.TargetNodeId == edge.TargetNodeId && e.TargetPort == edge.TargetPort)
                .Select(e => e.SourceNodeId)
                .Count();

            InputBuffer buffer = new(
                edge.TargetNodeId,
                edge.TargetPort,
                portDescriptor.Convergence,
                connectedSourceCount,
                portDescriptor.PersistAcrossRuns);

            buffers[bufferKey] = buffer;
        }

        return buffers;
    }

    private async Task EmitRunEventAsync(Guid runId, string type, CancellationToken cancellationToken, object? data = null)
    {
        EventEnvelope envelope = new(
            type: type,
            schemaVersion: EventEnvelope.CurrentSchemaVersion,
            timestamp: DateTimeOffset.UtcNow,
            runId: runId,
            parentRunId: null,
            nodeId: null,
            nodeType: null,
            loopContext: null,
            seq: null,
            data: data ?? new { },
            contentInfos: null);
        await _eventSink.AppendAsync(envelope, cancellationToken);
    }
}
