namespace Spondere.Core.Graphs;

/// <summary>One variable a graph declares.</summary>
/// <remarks>
/// A variable is a named value the graph's own nodes write and read, so it belongs to the graph rather than to a
/// node: the name is declared here once, and a variable node references the declaration by id. Renaming a
/// variable therefore changes one field, and every reference follows it.
/// The id is minted at creation and never changes, so a rename cannot break a reference. The name is the label a
/// surface shows and the name a write records on the stream.
/// The type names the graph type the variable holds, so a reader of a different type can be reported at
/// authoring time instead of failing at run time.
/// The default value is the text a reader finds when no write has landed on the stream yet. It is written
/// onto the stream at the first runtime build, so the first read of a variable finds a value.
/// </remarks>
public sealed record VariableDeclaration
{
    /// <summary>The variable's stable identity.</summary>
    /// <value>Minted at creation. Never changes, so a rename leaves every reference intact.</value>
    public string VariableId { get; }

    /// <summary>The variable's name.</summary>
    /// <value>The label a surface shows and the name a write records on the stream. May be renamed.</value>
    public string Name { get; }

    /// <summary>The graph type name the variable holds.</summary>
    /// <value>A registered graph type name, such as <c>StringValue</c>.</value>
    public string TypeName { get; }

    /// <summary>The default value a read finds before the first write.</summary>
    /// <value>The serialized text of the value, in the type's own encoding. Null on a declaration loaded from pre-change data; validation rejects it.</value>
    public string DefaultValue { get; }

    /// <summary>Creates a variable declaration.</summary>
    /// <param name="variableId">The variable's stable identity.</param>
    /// <param name="name">The variable's name.</param>
    /// <param name="typeName">The graph type name the variable holds.</param>
    /// <param name="defaultValue">The serialized default value, in the type's own encoding. A declaration loaded from pre-change data carries null; validation reports it.</param>
    public VariableDeclaration(string variableId, string name, string typeName, string defaultValue)
    {
        VariableId = variableId;
        Name = name;
        TypeName = typeName;
        DefaultValue = defaultValue;
    }
}
