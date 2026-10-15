using Spondere.Abstractions.Ports;

namespace Spondere.Abstractions.Nodes;

public sealed record NodeResult
{
    public required NodeStatus Status { get; init; }

    public string? Reason { get; init; }

    public required IReadOnlyDictionary<string, object?> Outputs { get; init; }

    // Entry point - starts the output builder with one output.
    public static OutputBuilder SetOutputPort<T>(OutputPort<T> port, T value) where T : class, Types.IGraphType
        => new OutputBuilder().Set(port, value);

    // Failure - returns NodeResult. The async state machine wraps it.
    public static NodeResult Fail(string? reason = null) =>
        new()
        {
            Status = NodeStatus.Failed,
            Reason = reason,
            Outputs = EmptyOutputs
        };

    private static readonly IReadOnlyDictionary<string, object?> EmptyOutputs =
        new Dictionary<string, object?>();
}