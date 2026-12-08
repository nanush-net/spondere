namespace Spondere.Abstractions.Ports;

/// <summary>A typed input port handle declared by a node.</summary>
/// <remarks>
/// The CLR type <typeparamref name="T"/> is the single source of truth for the wire type name, so the
/// handle carries no type name of its own. The handle is declaration-side only; the engine, the graph
/// validator, and the client read the <see cref="PortDescriptor"/> produced by <see cref="ToDescriptor"/>.
/// </remarks>
/// <typeparam name="T">The graph type carried on the port.</typeparam>
public sealed class InputPort<T> where T : Types.IGraphType
{
    /// <summary>The port's name.</summary>
    /// <value>Set at construction. Matched against the target port name of a graph edge. Not checked for uniqueness at construction time.</value>
    public string Name { get; }

    /// <summary>Whether the node requires a value on the port.</summary>
    /// <remarks>
    /// A required port with no delivered value and no default fails the read. A non-required port with no
    /// delivered value, no pinned graph value, and no profile value delivers nothing, and the node receives it
    /// as absent. A node with a non-required port must therefore either declare a default for the port (see
    /// <see cref="Nodes.NodeDefaults"/>; the reader falls back to it) or handle absence explicitly - a named failure
    /// or a documented fallback. Dereferencing an absent value is a defect, not an optional-port semantic.
    /// </remarks>
    /// <value>Set at construction, default true. Enforced when the node reads its inputs: a required port with no value and no default fails the read.</value>
    public bool Required { get; }

    /// <summary>How the port converges values from multiple connected sources.</summary>
    /// <value>Set at construction, default <see cref="ConvergenceSemantics.And"/>. Under And the node starts once every connected source has delivered; under Or the node starts on the first delivery.</value>
    public ConvergenceSemantics Convergence { get; }

    /// <summary>Whether the port's buffered value survives a completed run.</summary>
    /// <value>Set at construction, default false. When true the buffered value is kept across a completed run; a stopped run resets it with every other buffer.</value>
    public bool PersistAcrossRuns { get; }

    /// <summary>What the port carries, as the canvas shows it on hover.</summary>
    /// <value>Set at construction, empty by default. One sentence describing the value the port receives; the canvas pairs it with the port's name and type.</value>
    public string Tooltip { get; }

    /// <summary>Creates an input port handle.</summary>
    /// <param name="name">Port name. Matches the target port name used by graph edges.</param>
    /// <param name="required">Whether the node requires a value on the port. Default true. If you set this to false, the connection is optional, and if you don't specify a default value, make sure the node can handle null value</param>
    /// <param name="convergence">Convergence semantics for multiple connected sources. Default <see cref="ConvergenceSemantics.And"/>.</param>
    /// <param name="persistAcrossRuns">Whether the port's buffered value survives a completed run. Default false.</param>
    /// <param name="tooltip">What the port carries, as the canvas shows it on hover. Default empty.</param>
    public InputPort(string name, bool required = true,
        ConvergenceSemantics convergence = ConvergenceSemantics.And,
        bool persistAcrossRuns = false,
        string tooltip = "")
    {
        Name = name;
        this.Required = required;
        this.Convergence = convergence;
        this.PersistAcrossRuns = persistAcrossRuns;
        this.Tooltip = tooltip;
    }

    /// <summary>The wire type name for the port.</summary>
    /// <value>The CLR type name of <typeparamref name="T"/>.</value>
    public string TypeName => typeof(T).Name;

    /// <summary>Produces the port's data-model descriptor.</summary>
    /// <returns>A descriptor for the port with <see cref="PortDirection.Input"/>. Never null.</returns>
    public PortDescriptor ToDescriptor() => new(
        Name, TypeName, PortDirection.Input, Convergence, PersistAcrossRuns, Required, Tooltip);
}
