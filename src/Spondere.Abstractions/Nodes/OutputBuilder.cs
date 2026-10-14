using Spondere.Abstractions.Ports;

namespace Spondere.Abstractions.Nodes;

// Fluent output builder. Created via NodeResult.Set(). Chain additional outputs,
// then call Complete() to produce the NodeResult.
public sealed class OutputBuilder
{
    private readonly Dictionary<string, object?> _outputs = [];

    internal OutputBuilder() { }

    public OutputBuilder Set<T>(OutputPort<T> port, T value) where T : class, Types.IGraphType
    {
        _outputs[port.Name] = value;
        return this;
    }

    public NodeResult Complete() =>
        new() { Status = NodeStatus.Completed, Outputs = _outputs };
}