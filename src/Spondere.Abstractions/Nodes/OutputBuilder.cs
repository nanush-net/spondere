using Spondere.Abstractions.Ports;

namespace Spondere.Abstractions.Nodes;

/// <summary>Builds the outputs of a completed result.</summary>
/// <remarks>Create a builder through <see cref="NodeResult.SetOutputPort{T}"/>.</remarks>
public sealed class OutputBuilder
{
    private readonly Dictionary<string, object?> _outputs = [];

    internal OutputBuilder() { }

    /// <summary>Sets a value for an output port.</summary>
    /// <remarks>Setting the same port twice keeps the last value.</remarks>
    /// <typeparam name="T">The graph type carried on the port.</typeparam>
    /// <param name="port">The port the value belongs to. The value is stored under the port's name.</param>
    /// <param name="value">The value for the port.</param>
    /// <returns>The builder, for chaining. Never null.</returns>
    public OutputBuilder Set<T>(OutputPort<T> port, T value) where T : class, Types.IGraphType
    {
        _outputs[port.Name] = value;
        return this;
    }

    /// <summary>Produces the completed result.</summary>
    /// <returns>A completed result holding every value set on the builder. Never null.</returns>
    public NodeResult Complete() =>
        new() { Status = NodeStatus.Completed, Outputs = _outputs };
}
