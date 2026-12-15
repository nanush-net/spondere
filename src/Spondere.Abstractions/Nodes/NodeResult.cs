using Spondere.Abstractions.Ports;

namespace Spondere.Abstractions.Nodes;

/// <summary>The outcome of one node execution.</summary>
/// <remarks>
/// A result is either a completion or a failure. A completion carries the values for the node's output
/// ports; the engine delivers those values along the graph's edges. A failure carries a reason and no
/// outputs.
/// </remarks>
public sealed record NodeResult
{
    /// <summary>The result's status.</summary>
    public required NodeStatus Status { get; init; }

    /// <summary>The reason the node failed.</summary>
    /// <value>Set on a failure; null on a completion.</value>
    public string? Reason { get; init; }

    /// <summary>The values for the node's output ports, keyed by port name.</summary>
    /// <value>Empty on a failure. The engine delivers an entry only along an edge whose source port name matches.</value>
    public required IReadOnlyDictionary<string, object?> Outputs { get; init; }

    /// <summary>Starts a completed result with one output.</summary>
    /// <typeparam name="T">The graph type carried on the port.</typeparam>
    /// <param name="port">The output port the value belongs to.</param>
    /// <param name="value">The value for the port.</param>
    /// <returns>A builder holding the output. Chain <see cref="OutputBuilder.Set{T}"/> calls, then call <see cref="OutputBuilder.Complete"/>. Never null.</returns>
    public static OutputBuilder SetOutputPort<T>(OutputPort<T> port, T value) where T : class, Types.IGraphType
        => new OutputBuilder().Set(port, value);

    /// <summary>Creates a failed result.</summary>
    /// <param name="reason">Reason for the failure, or null when no reason is given.</param>
    /// <returns>A failed result with no outputs. Never null.</returns>
    public static NodeResult Fail(string? reason = null) =>
        new()
        {
            Status = NodeStatus.Failed,
            Reason = reason,
            Outputs = EmptyOutputs
        };

    /// <summary>Creates a completed result with no outputs.</summary>
    /// <remarks>For a node whose outputs are all conditional; the engine delivers nothing, and edges waiting on those ports stay unsatisfied.</remarks>
    /// <returns>A completed result with no outputs. Never null.</returns>
    public static NodeResult Complete() =>
        new()
        {
            Status = NodeStatus.Completed,
            Outputs = EmptyOutputs
        };

    private static readonly IReadOnlyDictionary<string, object?> EmptyOutputs =
        new Dictionary<string, object?>();
}
