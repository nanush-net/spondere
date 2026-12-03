using Microsoft.Extensions.Logging;
using Spondere.Abstractions;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Core;
using Spondere.Abstractions.Events;
using Spondere.Core.Events;
using Spondere.Core.Graphs;

namespace Spondere.Client.Engine.Runtime;

/// <summary>Runs one node and emits the node's terminal event.</summary>
/// <remarks>
/// The wrapper emits the node's start event, runs the implementation, and emits exactly one terminal event:
/// completed when the node returns a result, aborted when the run is cancelled. Engine bookkeeping events
/// are emitted with <see cref="CancellationToken.None"/>, so a cancelled run token cannot block the events
/// that report the abort.
/// Every event the wrapper emits carries the node's loop context, so a node's structural events are stamped
/// with the iterations it ran inside.
/// </remarks>
internal sealed class NodeExecutionWrapper(IEventSink eventSink, Guid runId, ILoggerFactory loggerFactory)
{
    private readonly ILogger<NodeExecutionWrapper> _logger = loggerFactory.CreateLogger<NodeExecutionWrapper>();

    /// <summary>Runs one node and reports its result.</summary>
    /// <remarks>Cancellation becomes data at this boundary: the wrapper returns null and the node is recorded as aborted.</remarks>
    /// <param name="node">The node to run.</param>
    /// <param name="nodeImplementation">The bound node implementation.</param>
    /// <param name="context">The node's execution context.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <param name="runCompleted">Completes when the run is finished; post-execution events are dropped once it is.</param>
    /// <returns>The node's result, or null when the run was cancelled before the node returned one.</returns>
    public async Task<NodeResult?> ExecuteAsync(GraphNode node, INode nodeImplementation, NodeContext context, CancellationToken cancellationToken, Task runCompleted)
    {
        if (cancellationToken.IsCancellationRequested)
            return null;

        await EmitEventAsync(StructuralEventTypes.NodeStarted, node, context.LoopContext, data: null, CancellationToken.None);

        try
        {
            NodeResult result = await nodeImplementation.ExecuteAsync(context, cancellationToken);

            // A node that failed returns its reason as data rather than throwing, so the run's event stream is the
            // only place it surfaces. Repeating it here is what makes the failure visible to whoever runs the
            // process, without every node needing a logger of its own.
            if (result.Status == NodeStatus.Failed)
            {
                _logger.LogError(
                    "Node {NodeId} ({NodeType}) failed in run {RunId}: {Reason}",
                    node.NodeId, node.NodeType, runId, result.Reason);
            }

            if (!runCompleted.IsCompleted)
                await EmitEventAsync(StructuralEventTypes.NodeCompleted, node, context.LoopContext, new NodeCompletedData(MapStatus(result.Status), result.Reason), CancellationToken.None);
            return result;
        }
        catch (OperationCanceledException)
        {
            if (runCompleted.IsCompleted)
                return null;

            try
            {
                await EmitEventAsync(StructuralEventTypes.NodeAborted, node, context.LoopContext, data: null, CancellationToken.None)
                    .WaitAsync(TimeSpan.FromSeconds(1));
            }
            catch (TimeoutException)
            {
                // Event sink hung during abort; run terminates anyway
            }
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Node {NodeId} ({NodeType}) threw in run {RunId}", node.NodeId, node.NodeType, runId);

            if (!runCompleted.IsCompleted)
            {
                try
                {
                    await EmitEventAsync(
                        StructuralEventTypes.NodeCompleted,
                        node,
                        context.LoopContext,
                        new NodeCompletedData("failed", ex.Message),
                        CancellationToken.None)
                        .WaitAsync(TimeSpan.FromSeconds(1));
                }
                catch (TimeoutException)
                {
                    // Event sink hung during failure reporting; the node still terminates
                }
            }
            return null;
        }
    }

    /// <summary>Maps a node status to the value recorded on the terminal event.</summary>
    /// <param name="status">The node's terminal status.</param>
    /// <returns>The status name. Never null.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="status"/> is not a known node status.</exception>
    private static string MapStatus(NodeStatus status) =>
        status switch
        {
            NodeStatus.Completed => "completed",
            NodeStatus.Failed => "failed",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown node status.")
        };

    /// <summary>Appends one structural event for the node to the run's stream.</summary>
    /// <param name="type">Event type name.</param>
    /// <param name="node">The node the event belongs to.</param>
    /// <param name="loopContext">The node's loop context, or null outside every loop.</param>
    /// <param name="data">Event payload, or null.</param>
    /// <param name="cancellationToken">Cancels the emission.</param>
    private async Task EmitEventAsync(
        string type,
        GraphNode node,
        IReadOnlyList<LoopContextEntry>? loopContext,
        object? data,
        CancellationToken cancellationToken)
    {
        EventEnvelope envelope = new(
            type: type,
            schemaVersion: EventEnvelope.CurrentSchemaVersion,
            timestamp: DateTimeOffset.UtcNow,
            runId: runId,
            parentRunId: null,
            nodeId: node.NodeId,
            nodeType: node.NodeType,
            loopContext: loopContext,
            seq: null,
            data: data ?? new { },
            contentInfos: null);
        await eventSink.AppendAsync(envelope, cancellationToken);
    }
}
