using Spondere.Abstractions.Types.Resources;
using Spondere.Core.Graphs;

namespace Spondere.Client.Engine.Validation;

/// <summary>Checks that a graph's variable declarations and the references to them agree.</summary>
/// <remarks>
/// A variable is declared once on the graph and referenced by id from the variable nodes that write and read it.
/// The checks are ordered the way the edge checks are: the declaration set first, then the references into it, so
/// a defect is reported once, at the level where the author can act on it.
/// </remarks>
internal static class VariableChecks
{
    /// <summary>Checks that every variable declares a non-empty default value.</summary>
    /// <remarks>
    /// The default seeds the stream at first runtime build, so a read before the first write finds a value.
    /// An empty default means the seed cannot be written, and the first read fails the same way it does without one.
    /// </remarks>
    /// <param name="variables">The variables the graph declares.</param>
    /// <returns>One issue per variable with an empty default, or an empty list when every variable has one.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckDeclarationDefaults(
        IReadOnlyList<VariableDeclaration> variables)
    {
        List<ValidationIssue> issues = [];

        foreach (VariableDeclaration variable in variables)
        {
            if (!string.IsNullOrEmpty(variable.DefaultValue))
                continue;

            issues.Add(new ValidationIssue(
                CheckNames.VariableDefaultRequired,
                variable.VariableId,
                $"variable '{variable.Name}' has no default value; the default seeds the stream so a read before the first write finds a value",
                "Set a default value on the variable in the graph inspector."));
        }

        return issues;
    }

    /// <summary>Checks that every variable id is declared once.</summary>
    /// <remarks>
    /// Ids are minted by the editor, so a duplicate id means two declarations claim one identity and a reference
    /// cannot say which it means.
    /// </remarks>
    /// <param name="variables">The variables the graph declares.</param>
    /// <returns>One issue per duplicated id, or an empty list when every id is declared once.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckDeclarationIdsUnique(IReadOnlyList<VariableDeclaration> variables)
    {
        List<ValidationIssue> issues = [];

        foreach (IGrouping<string, VariableDeclaration> duplicate in variables.GroupBy(v => v.VariableId))
        {
            if (duplicate.Count() > 1)
            {
                issues.Add(new ValidationIssue(
                    CheckNames.VariableIdUnique,
                    duplicate.Key,
                    $"variable id '{duplicate.Key}' is declared {duplicate.Count()} times, so a reference cannot say which variable it means",
                    "Delete the duplicate declarations, or recreate the variables so each gets its own id."));
            }
        }

        return issues;
    }

    /// <summary>Checks that no two variables of one type carry one name.</summary>
    /// <remarks>
    /// A duplicate name is not ambiguous to the engine - ids decide - but two variables of one type under one name
    /// read as one variable on every surface and on the tape, so it is reported rather than allowed to confuse the
    /// author.
    /// </remarks>
    /// <param name="variables">The variables the graph declares.</param>
    /// <returns>One issue per duplicated name, or an empty list when every name is declared once per type.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckDeclarationNamesUnique(IReadOnlyList<VariableDeclaration> variables)
    {
        List<ValidationIssue> issues = [];

        foreach (IGrouping<(string Name, string TypeName), VariableDeclaration> duplicate in
            variables.GroupBy(v => (v.Name, v.TypeName)))
        {
            if (duplicate.Count() > 1)
            {
                issues.Add(new ValidationIssue(
                    CheckNames.VariableNameUnique,
                    duplicate.First().VariableId,
                    $"variable name '{duplicate.Key.Name}' is declared {duplicate.Count()} times for type '{duplicate.Key.TypeName}'",
                    "Rename one of the variables; two variables of one type under one name read as the same variable everywhere."));
            }
        }

        return issues;
    }

    /// <summary>Checks that every variable node references a declared variable.</summary>
    /// <remarks>
    /// A node whose type is not registered belongs to the registration check, so it is skipped here. A reference
    /// naming no declaration is reported against the node, because that is the element the author repairs.
    /// </remarks>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="variables">The variables the graph declares.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <returns>One issue per dangling reference, or an empty list when every reference resolves.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckReferences(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<VariableDeclaration> variables,
        Dictionary<string, Abstractions.Nodes.NodeDescriptor?> nodeDescriptorsByNodeId)
    {
        HashSet<string> declaredIds = [.. variables.Select(v => v.VariableId)];

        List<ValidationIssue> issues = [];

        foreach (GraphNode node in nodes)
        {
            if (nodeDescriptorsByNodeId.GetValueOrDefault(node.NodeId) is not { } descriptor)
                continue;

            if (!DeclaresVariableField(descriptor))
                continue;

            string referencedId = ReadReferencedId(node);
            if (referencedId.Length == 0)
            {
                issues.Add(new ValidationIssue(
                    CheckNames.VariableReference,
                    node.NodeId,
                    $"node '{NodeLabel.Of(node)}' is a variable node but references no variable",
                    "Pick a variable on the node's name field."));
                continue;
            }

            if (declaredIds.Contains(referencedId))
                continue;

            issues.Add(new ValidationIssue(
                CheckNames.VariableReference,
                node.NodeId,
                $"node '{NodeLabel.Of(node)}' references variable '{referencedId}', which the graph does not declare",
                "Pick a declared variable on the node's name field, or create the variable the node needs."));
        }

        return issues;
    }

    /// <summary>Checks that a variable with readers has a writer.</summary>
    /// <remarks>
    /// A read with no prior write fails the node at run time, so the defect is reported at authoring time instead.
    /// The check reads the ports structurally: a writer declares <c>value</c> as an input and a reader declares it
    /// as an output, so no node type name is involved.
    /// A declared variable with no nodes at all is not reported - it is declared and not yet used.
    /// </remarks>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="variables">The variables the graph declares.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <returns>One issue per variable read but never written, or an empty list when every read has a writer.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckWriters(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<VariableDeclaration> variables,
        Dictionary<string, Abstractions.Nodes.NodeDescriptor?> nodeDescriptorsByNodeId)
    {
        if (variables.Count == 0)
            return [];

        HashSet<string> writtenIds = [];
        HashSet<string> readIds = [];

        foreach (GraphNode node in nodes)
        {
            if (nodeDescriptorsByNodeId.GetValueOrDefault(node.NodeId) is not { } descriptor)
                continue;

            if (!DeclaresVariableField(descriptor))
                continue;

            string referencedId = ReadReferencedId(node);
            if (referencedId.Length == 0)
                continue;

            if (descriptor.InputPorts.Any(port => port.Name == ValuePortName))
                writtenIds.Add(referencedId);

            if (descriptor.OutputPorts.Any(port => port.Name == ValuePortName))
                readIds.Add(referencedId);
        }

        List<ValidationIssue> issues = [];

        foreach (VariableDeclaration variable in variables)
        {
            if (!readIds.Contains(variable.VariableId) || writtenIds.Contains(variable.VariableId))
                continue;

            issues.Add(new ValidationIssue(
                CheckNames.VariableWriter,
                variable.VariableId,
                $"variable '{variable.Name}' is read but nothing in the graph writes it, so every read fails at run time",
                "Add a write variable node for it, or remove the readers."));
        }

        return issues;
    }

    /// <summary>The name of the port a variable node carries its value on.</summary>
    /// <value>A writer declares it as an input, a reader as an output.</value>
    private const string ValuePortName = "value";

    /// <summary>Reports whether a node declares the variable reference field.</summary>
    /// <param name="descriptor">The node type's descriptor.</param>
    /// <returns>True when the node type declares a value field carrying the variable reference.</returns>
    private static bool DeclaresVariableField(Abstractions.Nodes.NodeDescriptor descriptor) =>
        (descriptor.ValueFields ?? [])
            .Any(field => field.TypeName == typeof(VariableName).Name);

    /// <summary>Reads the variable id a node's config references.</summary>
    /// <remarks>The reference is a graph value on the node, so it arrives as JSON under the field's name.</remarks>
    /// <param name="node">The node to read.</param>
    /// <returns>The referenced id, or an empty string when the node sets no reference.</returns>
    private static string ReadReferencedId(GraphNode node)
    {
        if (node.Config is null || !node.Config.Values.TryGetValue(VariableFieldName, out System.Text.Json.JsonElement value))
            return string.Empty;

        if (value.ValueKind != System.Text.Json.JsonValueKind.Object)
            return string.Empty;

        foreach (System.Text.Json.JsonProperty property in value.EnumerateObject())
        {
            if (property.NameEquals(VariableIdKey) && property.Value.ValueKind == System.Text.Json.JsonValueKind.String)
                return property.Value.GetString() ?? string.Empty;
        }

        return string.Empty;
    }

    /// <summary>The value field name the variable nodes declare for the reference.</summary>
    private const string VariableFieldName = "name";

    /// <summary>The stored key the reference's id member serializes to.</summary>
    private const string VariableIdKey = "variable_id";
}
