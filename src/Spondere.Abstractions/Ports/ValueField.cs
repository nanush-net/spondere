namespace Spondere.Abstractions.Ports;

/// <summary>A typed value field declared by a node.</summary>
/// <remarks>
/// A value field carries a node's non-port configuration through the config pipeline, alongside the
/// node's input ports. Surfacing works the same way for both: the graph author flags it, and a type that
/// surfaces itself always does. The one difference is the route - a value field has no edge, so when nothing
/// resolves the runtime uses <see cref="Default"/>. The CLR type <typeparamref name="T"/> is the single source of truth for the wire
/// type name, so the handle carries no type name of its own. The handle is declaration-side only; the
/// extractor, the graph validator, and the client read the <see cref="ValueFieldDescriptor"/> produced by
/// <see cref="ToDescriptor"/>.
/// </remarks>
/// <typeparam name="T">The graph type carried by the value field.</typeparam>
public sealed class ValueField<T> where T : Types.IGraphType
{
    /// <summary>The value field's name.</summary>
    /// <value>Set at construction. Keyed as <c>&lt;node-id&gt;.&lt;field-name&gt;</c> in the config surface. Not checked for uniqueness at construction time.</value>
    public string Name { get; }

    /// <summary>The value field's default value.</summary>
    /// <value>Set at construction. A value field always has a default; config overrides it when present.</value>
    public T Default { get; }

    /// <summary>What the field carries, as the inspector shows it on hover.</summary>
    /// <value>Set at construction, empty by default. One sentence describing the value the field carries; the inspector pairs it with the field's name and type.</value>
    public string Tooltip { get; }

    /// <summary>Creates a value field handle.</summary>
    /// <param name="name">Value field name. Keyed as <c>&lt;node-id&gt;.&lt;field-name&gt;</c> in the config surface.</param>
    /// <param name="Default">The value field's default value. Required; a value field has no absent state.</param>
    /// <param name="tooltip">What the field carries, as the inspector shows it on hover. Default empty.</param>
    public ValueField(string name, T Default, string tooltip = "")
    {
        Name = name;
        this.Default = Default;
        Tooltip = tooltip;
    }

    /// <summary>The wire type name for the value field.</summary>
    /// <value>The CLR type name of <typeparamref name="T"/>.</value>
    public string TypeName => typeof(T).Name;

    /// <summary>Produces the value field's data-model descriptor.</summary>
    /// <returns>A descriptor for the value field. Never null.</returns>
    public ValueFieldDescriptor ToDescriptor() => new(
        Name, TypeName, Default, Tooltip);
}
