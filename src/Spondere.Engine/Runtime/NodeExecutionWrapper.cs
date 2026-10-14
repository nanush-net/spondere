using Microsoft.Extensions.Logging;
using Spondere.Abstractions;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Core;
using Spondere.Abstractions.Events;
using Spondere.Core.Events;
using Spondere.Core.Graphs;

namespace Spondere.Engine.Runtime;

internal sealed class NodeExecutionWrapper(IEventSink eventSink, Guid runId, ILoggerFactory loggerFactory)
{
    private readonly ILogger<NodeExecutionWrapper> _logger = loggerFactory.CreateLogger<NodeExecutionWrapper>();

    public async Task<NodeResult?> ExecuteAsync(GraphNode node, INode nodeImplementation, NodeContext context, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return null;

        // Engine bookkeeping emissions use CancellationToken.None - a canceled run token must never
        // block the events reporting the abort.
        await EmitEventAsync(StructuralEventTypes.NodeStarted, node, data: null, CancellationToken.None);

        // Cancellation converts to data at this boundary: null result, node_aborted emitted.
        // Every started node reaches exactly one terminal event; the reason is run-scoped on run_aborted.
        try
        {
            NodeResult result = await nodeImplementation.ExecuteAsync(context, cancellationToken);
            await EmitEventAsync(StructuralEventTypes.NodeCompleted, node, new NodeCompletedData(MapStatus(result.Status), result.Reason), CancellationToken.None);
            return result;
        }
        catch (OperationCanceledException)
        {
            await EmitEventAsync(StructuralEventTypes.NodeAborted, node, data: null, CancellationToken.None);
            return null;
        }
    }

    private static string MapStatus(NodeStatus status) =>
        status switch
        {
            NodeStatus.Completed => "completed",
            NodeStatus.Failed => "failed",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown node status.")
        };

    private async Task EmitEventAsync(string type, GraphNode node, object? data, CancellationToken cancellationToken)
    {
        EventEnvelope envelope = new(
            type: type,
            schemaVersion: EventEnvelope.CurrentSchemaVersion,
            timestamp: DateTimeOffset.UtcNow,
            runId: runId,
            parentRunId: null,
            nodeId: node.NodeId,
            nodeType: node.NodeType,
            loopContext: null,
            seq: null,
            data: data ?? new { });
        await eventSink.AppendAsync(envelope, cancellationToken);
    }
}