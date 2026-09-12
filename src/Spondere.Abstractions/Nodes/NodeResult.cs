using Spondere.Abstractions.Ports;

namespace Spondere.Abstractions.Nodes;

public sealed record NodeResult
{
    public required NodeStatus Status { get; init; }

    public string? Reason { get; init; }

    public required IReadOnlyDictionary<string, object?> Outputs { get; init; }

    public static NodeResult Completed(IReadOnlyDictionary<string, object?> outputs) =>
        new() { Status = NodeStatus.Completed, Outputs = outputs };

    public static NodeResult Failed(string? reason = null) =>
        new() { Status = NodeStatus.Failed, Reason = reason, Outputs = EmptyOutputs };

    private static readonly IReadOnlyDictionary<string, object?> EmptyOutputs =
        new Dictionary<string, object?>();
}