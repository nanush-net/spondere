using Spondere.Abstractions.Ports;

namespace Spondere.Abstractions.Nodes;

// Fluent defaults builder. Created via NodeDefaults.Create(). Chain With() calls,
// then call Build() to produce the NodeDefaults.
public sealed class DefaultsBuilder
{
    private readonly Dictionary<string, object?> _values = [];

    internal DefaultsBuilder() { }

    public DefaultsBuilder SetDefault<T>(InputPort<T> port, T value) where T : class, Types.IGraphType
    {
        _values[port.Name] = value;
        return this;
    }

    public NodeDefaults Build() =>
        new() { Values = _values };
}
