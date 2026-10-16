using Spondere.Abstractions.Ports;

namespace Spondere.Abstractions.Nodes;

/// <summary>Builds a set of node default values.</summary>
/// <remarks>Create a builder through <see cref="NodeDefaults.Create"/>.</remarks>
public sealed class DefaultsBuilder
{
    private readonly Dictionary<string, object?> _values = [];

    internal DefaultsBuilder() { }

    /// <summary>Sets the default value for an input port.</summary>
    /// <remarks>Setting the same port twice keeps the last value.</remarks>
    /// <typeparam name="T">The graph type carried on the port.</typeparam>
    /// <param name="port">The port the default applies to. The default is stored under the port's name.</param>
    /// <param name="value">The default value.</param>
    /// <returns>The builder, for chaining. Never null.</returns>
    public DefaultsBuilder SetDefault<T>(InputPort<T> port, T value) where T : class, Types.IGraphType
    {
        _values[port.Name] = value;
        return this;
    }

    /// <summary>Produces the set of defaults.</summary>
    /// <returns>The defaults holding every value set on the builder. Never null.</returns>
    public NodeDefaults Build() =>
        new() { Values = _values };
}
