namespace Spondere.Abstractions.Types.Resources;

/// <summary>A variable node's reference to a declared graph variable.</summary>
/// <remarks>
/// A variable is declared once on the graph, so a variable node carries a reference rather than a name of its
/// own. <see cref="VariableId"/> is that reference and is what a reader matches a write on, so renaming a
/// variable cannot break the wiring between a writer and a reader.
/// <see cref="Text"/> is the variable's name as the node last saw it. A node has no access to the graph's
/// declarations, so the name it records on the stream comes from here; a rename updates it, and a missed update
/// leaves a stale label on the tape without breaking anything that runs.
/// The type is graph-only: a variable is the graph's own structure, so no profile carries it or overrides it.
/// </remarks>
public sealed record VariableName : IGraphType
{
    /// <summary>The id of the variable declaration this node references.</summary>
    /// <value>Empty when the author has not picked a variable yet. Not a declared field: it identifies a
    /// declaration rather than carrying part of the value, so no surface renders it as an editable member.</value>
    public string VariableId { get; init; } = "";

    /// <summary>The variable's name, as the node last saw it.</summary>
    /// <value>Empty when the author has not picked a variable yet.</value>
    public string Text { get; init; } = "";

    /// <summary>The type metadata for the reference.</summary>
    public static GraphTypeDefinition GraphTypeDefinition =>
        new()
        {
            ClrType = typeof(VariableName),
            SupportsPool = false,
            SupportsEmbedded = true,
            IsGraphOnly = true,
            Fields =
            [
                new() { Name = nameof(Text), Widget = Widget.VariableName }
            ]
        };
}
