using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;
using Spondere.Client.Config;
using Spondere.Core.Graphs;

namespace Spondere.Client.Engine.Validation;

/// <summary>Checks that a node's config choices fit the value kinds its types carry.</summary>
/// <remarks>
/// An input and a value field carry a type, and the type decides how a value reaches the pipeline: an embedded
/// type leaves the choice to the author, a pool-only type always surfaces, a type that is both leaves the
/// choice to the author, and a type with no value kind never surfaces. A config choice that contradicts the
/// type is a defect the author has to fix, so it is reported rather than silently ignored.
/// </remarks>
internal static class ConfigValueKindChecks
{
    /// <summary>Checks every node's config choices against the value kinds its types carry.</summary>
    /// <remarks>An unregistered node type belongs to the registration check, so it is skipped here.</remarks>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="graphTypeRegistry">The registry the port types resolve against.</param>
    /// <returns>One issue per config choice that does not fit its type. Empty when every node fits.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckConfigValueKinds(
        IReadOnlyList<GraphNode> nodes,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        GraphTypeRegistry graphTypeRegistry)
    {
        List<ValidationIssue> issues = [];

        foreach (GraphNode node in nodes)
        {
            if (nodeDescriptorsByNodeId[node.NodeId] is not { } descriptor)
                continue;

            issues.AddRange(CheckConfigValueKinds(node, descriptor, graphTypeRegistry));
        }

        return issues;
    }

    /// <summary>Checks every input of a node against the value kind its type carries.</summary>
    /// <remarks>
    /// A type that is not registered is reported by the config extractor, so it is skipped here rather than
    /// reported twice. Ports and value fields are checked alike, because surfacing works the same way for both.
    /// </remarks>
    /// <param name="node">The node to check.</param>
    /// <param name="descriptor">The node type's descriptor.</param>
    /// <param name="graphTypeRegistry">The registry the port types resolve against.</param>
    /// <returns>One issue per input whose config choices do not fit its type. Empty when every input fits.</returns>
    private static IReadOnlyList<ValidationIssue> CheckConfigValueKinds(
        GraphNode node,
        NodeDescriptor descriptor,
        GraphTypeRegistry graphTypeRegistry)
    {
        List<ValidationIssue> issues = [];

        foreach (PortDescriptor port in descriptor.InputPorts)
        {
            if (!graphTypeRegistry.HasDefinition(port.TypeName))
                continue;

            ValidationIssue? issue = CheckConfigValueKind(node, port, graphTypeRegistry.ResolveDefinition(port.TypeName));
            if (issue is not null)
                issues.Add(issue);
        }

        foreach (ValueFieldDescriptor field in descriptor.ValueFields ?? [])
        {
            if (!graphTypeRegistry.HasDefinition(field.TypeName))
                continue;

            ValidationIssue? issue = CheckValueFieldConfigValueKind(node, field, graphTypeRegistry.ResolveDefinition(field.TypeName));
            if (issue is not null)
                issues.Add(issue);
        }

        return issues;
    }

    /// <summary>Checks one value field against the value kind its type carries.</summary>
    /// <remarks>
    /// A field whose type carries no value kind cannot be supplied by config at all, so declaring it promises a
    /// value the pipeline can never deliver. Surfacing is not a mistake to report for an ordinary embedded type:
    /// a value field follows the same author choice a port does, so listing it in the node's surfaced inputs is
    /// the normal state.
    /// A graph-only type is the exception: surfacing is exactly what its declaration forbids, so a surfacing
    /// choice on it reports rather than being silently ignored.
    /// </remarks>
    /// <param name="node">The node the field belongs to.</param>
    /// <param name="field">The value field to check.</param>
    /// <param name="graphTypeDefinition">The field type's metadata.</param>
    /// <returns>An issue naming the mismatched choice, or null when the field fits its type.</returns>
    private static ValidationIssue? CheckValueFieldConfigValueKind(
        GraphNode node,
        ValueFieldDescriptor field,
        GraphTypeDefinition graphTypeDefinition)
    {
        if (!graphTypeDefinition.IsSurfaced)
        {
            return new ValidationIssue(
                CheckNames.ConfigValueKind,
                $"{node.NodeId}.{field.Name}",
                $"node '{NodeLabel.Of(node)}' has value field '{field.Name}' carrying type '{field.TypeName}', which takes no config value",
                "Remove the value field, or use a type that carries a pool reference or an embedded value.");
        }

        if (graphTypeDefinition.IsGraphOnly && node.Config?.SurfacedInputs.Contains(field.Name) == true)
        {
            return new ValidationIssue(
                CheckNames.ConfigValueKind,
                $"{node.NodeId}.{field.Name}",
                $"node '{NodeLabel.Of(node)}' has value field '{field.Name}' carrying graph-only type '{field.TypeName}', which never reaches a profile, but the node surfaces it",
                "Unsurface the field; a graph-only value is set on the graph and no profile can override it.");
        }

        return null;
    }

    /// <summary>Checks one input's config choices against the value kind its type carries.</summary>
    /// <remarks>
    /// A type that carries no value kind never surfaces, so an author value on it has nowhere to be read. A
    /// pool-only type always surfaces, so a surfacing choice on it is redundant and reports instead of silently
    /// doing nothing. An embedded type leaves the choice to the author, so either shape is valid - and a type
    /// that is both pool and embedded does too, the author choosing a fixed embedded value over a pool entry.
    /// </remarks>
    /// <param name="node">The node the input belongs to.</param>
    /// <param name="port">The input port to check.</param>
    /// <param name="graphTypeDefinition">The port type's metadata.</param>
    /// <returns>An issue naming the mismatched choice, or null when the choice fits the type.</returns>
    private static ValidationIssue? CheckConfigValueKind(GraphNode node, PortDescriptor port, GraphTypeDefinition graphTypeDefinition)
    {
        bool hasAuthorValue = node.Config?.Values.ContainsKey(port.Name) == true;
        bool authorSurfaced = node.Config?.SurfacedInputs.Contains(port.Name) == true;

        if (!graphTypeDefinition.IsSurfaced && hasAuthorValue)
        {
            return new ValidationIssue(
                CheckNames.ConfigValueKind,
                $"{node.NodeId}.{port.Name}",
                $"node '{NodeLabel.Of(node)}' has input '{port.Name}' carrying type '{port.TypeName}', which takes no config value, but the node sets one",
                "Remove the value from the node config; this input is supplied by its port.");
        }

        if (graphTypeDefinition.SupportsPool && !graphTypeDefinition.SupportsEmbedded && authorSurfaced)
        {
            return new ValidationIssue(
                CheckNames.ConfigValueKind,
                $"{node.NodeId}.{port.Name}",
                $"node '{NodeLabel.Of(node)}' has input '{port.Name}' carrying pool-only type '{port.TypeName}', which always surfaces, but the node sets a surfacing choice",
                "Remove the input from the node's surfaced inputs; a pool-only input surfaces without being flagged.");
        }

        if (graphTypeDefinition.IsGraphOnly && authorSurfaced)
        {
            return new ValidationIssue(
                CheckNames.ConfigValueKind,
                $"{node.NodeId}.{port.Name}",
                $"node '{NodeLabel.Of(node)}' has input '{port.Name}' carrying graph-only type '{port.TypeName}', which never reaches a profile, but the node surfaces it",
                "Remove the input from the node's surfaced inputs; a graph-only value is set on the graph and no profile can override it.");
        }

        return null;
    }
}
