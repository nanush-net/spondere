namespace Spondere.Abstractions.Ports;

/// <summary>An output port handle declared by a node.</summary>
/// <remarks>
/// The CLR type <typeparamref name="T"/> is the single source of truth for the wire type name, so the
/// handle carries no type name of its own. The handle is declaration-side only; the engine, the graph
/// validator, and the client read the <see cref="PortDescriptor"/> produced by <see cref="ToDescriptor"/>.
/// </remarks>
/// <typeparam name="T">The graph type carried on the port.</typeparam>
public sealed class OutputPort<T> where T : Types.IGraphType
{
    /// <summary>The port's name.</summary>
    /// <value>Set at construction. Matched against the source port name of a graph edge. Not checked for uniqueness at construction time.</value>
    public string Name { get; }

    /// <summary>What the port carries, as the canvas shows it on hover.</summary>
    /// <value>Set at construction, empty by default. One sentence describing the value the port emits; the canvas pairs it with the port's name and type.</value>
    public string Tooltip { get; }

    /// <summary>Creates an output port handle.</summary>
    /// <param name="name">Port name. Matches the source port name used by graph edges.</param>
    /// <param name="tooltip">What the port carries, as the canvas shows it on hover. Default empty.</param>
    public OutputPort(string name, string tooltip = "")
    {
        Name = name;
        Tooltip = tooltip;
    }

    /// <summary>The wire type name for the port.</summary>
    /// <value>The CLR type name of <typeparamref name="T"/>.</value>
    public string TypeName => typeof(T).Name;

    /// <summary>Produces the port's data-model descriptor.</summary>
    /// <returns>A descriptor for the port with <see cref="PortDirection.Output"/>. Never null.</returns>
    public PortDescriptor ToDescriptor() => new(
        Name, TypeName, PortDirection.Output, Tooltip: Tooltip);
}
