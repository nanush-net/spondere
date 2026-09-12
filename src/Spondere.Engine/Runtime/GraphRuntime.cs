using Microsoft.Extensions.Logging;
using Spondere.Abstractions;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Core;
using Spondere.Core.Events;
using Spondere.Core.Graphs;
using Spondere.Engine.Registries;
using Spondere.Engine.Validation;

namespace Spondere.Engine.Runtime;

internal sealed class GraphRuntime
{
    private readonly IEventSink _eventSink;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<GraphRuntime> _logger;
    private readonly NodeBinder _binder;
    private readonly IReadOnlyList<GraphNode> _nodes;
    private readonly IReadOnlyList<GraphEdge> _edges;

    private readonly string _graphHash;

    private Dictionary<string, NodeInputState> _nodeInputStates = [];
    private Dictionary<string, InputBuffer> _buffers = [];
    private Dictionary<string, List<InputBuffer>> _buffersByNode = [];
    private Dictionary<string, List<GraphEdge>> _edgesBySource = [];
    private GraphRunState? _run;
    private Dictionary<string, object?> _triggerPayloads = [];
    private CapabilityScope? _capabilityScope;

    internal GraphRuntime(
        IEventSink eventSink,
        ILoggerFactory loggerFactory,
        ValidatedGraph graph,
        NodeRegistry nodeRegistry,
        CapabilityRegistry capabilityRegistry)
    {
        _eventSink = eventSink;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<GraphRuntime>();
        _nodes = graph.Nodes;
        _edges = graph.Edges;
        _graphHash = graph.GraphHash;
        _binder = new NodeBinder(eventSink, loggerFactory, _nodes, _edges, nodeRegistry, capabilityRegistry);
    }

    internal void Init()
    {
        _binder.Bind();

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
    }

    internal Task InvokeTriggerNode(string nodeId, object? payload = null)
    {
        _triggerPayloads[nodeId] = payload;
        GetNodeInputState(nodeId).SatisfyExternally();

        return _run is not null ? _run.Completion.Task : Task.CompletedTask;
    }

    internal void StopRun(string? reason)
    {
        GraphRunState? run = _run;
        if (run is null)
            throw new InvalidOperationException("No active run to stop.");

        run.Stop(reason);
    }

    private void OnNodeSatisfied(string nodeId)
    {
        GraphRunState? run = _run;
        if (run is null)
            run = StartRun();

        if (!run.TryBeginNode())
            return;

        StartNode(_binder.NodesById[nodeId], run);
    }

    private GraphRunState StartRun()
    {
        GraphRunState run = new(Guid.NewGuid());
        _capabilityScope = new CapabilityScope(run, _binder);
        _run = run;
        _ = RunUntilCompletedAsync(run);
        return run;
    }

    private void StartNode(GraphNode node, GraphRunState run)
    {
        _logger.LogInformation("Started node {NodeId} ({NodeType})", node.NodeId, node.NodeType);

        NodeContext context = CreateNodeContext(node);
        _triggerPayloads.Remove(node.NodeId);

        _nodeInputStates[node.NodeId].Reset();

        _ = ExecuteNodeAsync(node, run, context);
    }

    private NodeInputState GetNodeInputState(string nodeId)
    {
        if (!_nodeInputStates.TryGetValue(nodeId, out NodeInputState? state))
            throw new InvalidOperationException($"Node '{nodeId}' not part of this graph.");

        return state;
    }

    private async Task RunUntilCompletedAsync(GraphRunState run)
    {
        await EmitRunEventAsync(run.RunId, StructuralEventTypes.RunStarted, run.CancellationToken, new { graph_hash = _graphHash });
        await run.Completion.Task;

        if (run.Stopped)
        {
            // Aborted runs reset walk state - buffers, input states, payload slots.
            // Completed runs persist buffers (queue-node content).
            ResetRunState();
            await EmitRunEventAsync(run.RunId, StructuralEventTypes.RunAborted, CancellationToken.None, new { reason = run.StopReason });
            _run = null;
            return;
        }

        await EmitRunEventAsync(run.RunId, StructuralEventTypes.RunCompleted, run.CancellationToken);
        _run = null;
    }

    private NodeContext CreateNodeContext(GraphNode node)
    {
        Dictionary<string, IReadOnlyList<object?>> inputs = [];
        foreach (InputBuffer buffer in _buffersByNode[node.NodeId])
            inputs[buffer.PortName] = buffer.Consume();

        return new NodeContext(
            node.NodeId,
            inputs,
            _triggerPayloads.GetValueOrDefault(node.NodeId),
            _capabilityScope!.ProvidersSnapshot(node));
    }

    private async Task ExecuteNodeAsync(GraphNode node, GraphRunState run, NodeContext context)
    {
        NodeExecutionWrapper wrapper = new(_eventSink, run.RunId, _loggerFactory);

        NodeResult? result = await wrapper.ExecuteAsync(
            node,
            _binder.GetNodeImplementation(node.NodeId),
            context,
            run.CancellationToken);

        if (result is not null)
            DeliverOutputs(node, result);

        if (run.TryEndNode())
            run.Completion.TrySetResult();
    }

    private void ResetRunState()
    {
        foreach (InputBuffer buffer in _buffers.Values)
            buffer.Consume();

        foreach (NodeInputState state in _nodeInputStates.Values)
            state.Reset();

        _triggerPayloads.Clear();
    }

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
            buffer.Append(node.NodeId, value);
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

            PortDescriptor portDescriptor = _binder.InputPortsByNode[edge.TargetNodeId]
                .First(p => p.Name == edge.TargetPort);

            int connectedSourceCount = _edges
                .Where(e => e.TargetNodeId == edge.TargetNodeId && e.TargetPort == edge.TargetPort)
                .Select(e => e.SourceNodeId)
                .Count();

            InputBuffer buffer = new(
                edge.TargetNodeId,
                edge.TargetPort,
                portDescriptor.Convergence,
                connectedSourceCount);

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
            data: data ?? new { });
        await _eventSink.AppendAsync(envelope, cancellationToken);
    }
}