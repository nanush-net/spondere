using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;
using Spondere.Config;
using Spondere.Core.Graphs;

namespace Spondere.Engine.Validation;

/// <summary>Checks that a node's config choices fit the value kinds its types carry.</summary>
/// <remarks>
/// An input and a value field carry a type, and the type decides how a value reaches the pipeline: an embedded
/// type leaves the choice to the author, a pool type always surfaces, and a type with no value kind never
/// surfaces. A config choice that contradicts the type is a defect the author has to fix, so it is reported
/// rather than silently ignored.
/// </remarks>
internal static class ConfigValueKindChecks
{
    /// <summary>Checks every input of a node against the value kind its type carries.</summary>
    /// <remarks>A type that is not registered belongs to the config extractor's issue, so it is skipped here rather than reported twice.</remarks>
    /// <param name="node">The node to check.</param>
    /// <param name="descriptor">The node type's descriptor.</param>
    /// <param name="typeRegistry">The registry the port types resolve against.</param>
    /// <returns>One issue per input whose config choices do not fit its type. Empty when every input fits.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckConfigValueKinds(
        GraphNode node,
        NodeDescriptor descriptor,
        TypeRegistry typeRegistry)
    {
        List<ValidationIssue> issues = [];

        foreach (PortDescriptor port in descriptor.InputPorts)
        {
            if (!typeRegistry.HasDefinition(port.TypeName))
                continue;

            ValidationIssue? issue = CheckConfigValueKind(node, port, typeRegistry.ResolveDefinition(port.TypeName));
            if (issue is not null)
                issues.Add(issue);
        }

        foreach (ValueFieldDescriptor field in descriptor.ValueFields ?? [])
        {
            if (!typeRegistry.HasDefinition(field.TypeName))
                continue;

            ValidationIssue? issue = CheckValueFieldConfigValueKind(node, field, typeRegistry.ResolveDefinition(field.TypeName));
            if (issue is not null)
                issues.Add(issue);
        }

        return issues;
    }

    /// <summary>Checks one value field against the value kind its type carries.</summary>
    /// <remarks>
    /// A value field surfaces unconditionally - it is not a port, so no edge can supply it, and the extractor
    /// emits it without consulting the node's surfacing list. Two authoring mistakes follow from that and are
    /// reported here. A field whose type carries no value kind cannot be supplied by config at all, so
    /// declaring it promises a value the pipeline can never deliver. A field name in the node's surfaced
    /// inputs is a no-op flag, because the field surfaces whether or not it is listed.
    /// </remarks>
    /// <param name="node">The node the field belongs to.</param>
    /// <param name="field">The value field to check.</param>
    /// <param name="typeDefinition">The field type's metadata.</param>
    /// <returns>An issue naming the mismatched choice, or null when the field fits its type.</returns>
    internal static ValidationIssue? CheckValueFieldConfigValueKind(
        GraphNode node,
        ValueFieldDescriptor field,
        TypeDefinition typeDefinition)
    {
        if (!typeDefinition.IsSurfaced)
        {
            return new ValidationIssue(
                "config-value-kind",
                $"{node.NodeId}.{field.Name}",
                $"value field '{field.Name}' carries type '{field.TypeName}', which takes no config value",
                "Remove the value field, or use a type that carries a pool reference or an embedded value.");
        }

        if (node.Config?.SurfacedInputs.Contains(field.Name) == true)
        {
            return new ValidationIssue(
                "config-value-kind",
                $"{node.NodeId}.{field.Name}",
                $"value field '{field.Name}' always surfaces, but the node lists it in its surfaced inputs",
                "Remove the field name from the node's surfaced inputs; a value field surfaces without being flagged.");
        }

        return null;
    }

    /// <summary>Checks one input's config choices against the value kind its type carries.</summary>
    /// <remarks>
    /// A type that carries no value kind never surfaces, so an author value on it has nowhere to be read. A
    /// pool type always surfaces, so a surfacing choice on it is redundant and reports instead of silently
    /// doing nothing. An embedded type leaves the choice to the author, so either shape is valid.
    /// </remarks>
    /// <param name="node">The node the input belongs to.</param>
    /// <param name="port">The input port to check.</param>
    /// <param name="typeDefinition">The port type's metadata.</param>
    /// <returns>An issue naming the mismatched choice, or null when the choice fits the type.</returns>
    internal static ValidationIssue? CheckConfigValueKind(GraphNode node, PortDescriptor port, TypeDefinition typeDefinition)
    {
        bool hasAuthorValue = node.Config?.Values.ContainsKey(port.Name) == true;
        bool authorSurfaced = node.Config?.SurfacedInputs.Contains(port.Name) == true;

        if (!typeDefinition.IsSurfaced && hasAuthorValue)
        {
            return new ValidationIssue(
                "config-value-kind",
                $"{node.NodeId}.{port.Name}",
                $"input '{port.Name}' carries type '{port.TypeName}', which takes no config value, but the node sets one",
                "Remove the value from the node config; this input is supplied by its port.");
        }

        if (typeDefinition.SupportsPool && authorSurfaced)
        {
            return new ValidationIssue(
                "config-value-kind",
                $"{node.NodeId}.{port.Name}",
                $"input '{port.Name}' carries pool type '{port.TypeName}', which always surfaces, but the node sets a surfacing choice",
                "Remove the input from the node's surfaced inputs; a pool input surfaces without being flagged.");
        }

        return null;
    }
}
