namespace Spondere.Abstractions.Types;

/// <summary>The config surface of a graph type.</summary>
/// <remarks>
/// The surfacing decision is what this axis carries: whether a type surfaces itself, whether the graph
/// author decides, or whether it does not surface at all. The value kind, a pool reference against a
/// free-form value, lives on <see cref="TypeDefinition.SupportsPool"/> and
/// <see cref="TypeDefinition.SupportsFreeForm"/>, not here.
/// </remarks>
public enum Surfacing
{
    /// <summary>The type does not surface in the configuration surface.</summary>
    None,

    /// <summary>The type surfaces itself; the graph author does not configure it.</summary>
    Auto,

    /// <summary>The graph author decides whether and how the type surfaces.</summary>
    Authored
}
