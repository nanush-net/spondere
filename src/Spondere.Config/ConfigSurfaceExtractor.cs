using System.Text.Json;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;
using Spondere.Core.Config;
using Spondere.Core.Graphs;

namespace Spondere.Config;

/// <summary>Walks a graph and reads the config surface each node declare.</summary>
/// <remarks>
/// The walk produces the config surface for the inputs it can resolve, and a keyed issue for each state it
/// cannot classify. An unregistered node type is reported as an issue so contract misuse reports instead of
/// crashing. Extraction is not gated by graph validation.
/// An input a graph edge targets is not config-surfaced: a port value wins over a config value. An
/// unconnected input surfaces when its type always surfaces, or when the graph author flagged it.
/// A registered type that config cannot provide, because it supports neither a pool nor an embedded value,
/// stays a canvas port and is never config-surfaced. A port whose type is not registered is reported as an
/// issue and skipped as an input; the user installs the type provider, and the input is never dropped
/// silently.
/// An input the author flagged but whose type always surfaces is not surfaced twice: the type decides.
/// An embedded input the author did not flag still surfaces when the author set a value on it, because a set
/// value that no profile may override is a fixed value, and it needs a delivery route to reach the node.
/// A value field is not a port, so it has no edge and always surfaces; its graph value, then its default,
/// covers it when the profile holds no entry. A value field whose type is not registered is reported as an
/// issue and skipped.
/// The activation placeholder carries no data and is never registered, so it is skipped before the
/// definition lookup.
/// </remarks>
internal static class ConfigSurfaceExtractor
{
    /// <summary>Extracts a graph's config surface.</summary>
    /// <param name="graph">The graph to walk.</param>
    /// <param name="nodeDescriptorLookup">Lookup for node descriptors and defaults.</param>
    /// <param name="typeRegistry">Registry the port types resolve against.</param>
    /// <returns>The extracted surface and every issue raised. Never null.</returns>
    public static ExtractionOutcome Extract(
        ArchetypeGraph graph,
        INodeDescriptorLookup nodeDescriptorLookup,
        TypeRegistry typeRegistry)
    {
        HashSet<(string NodeId, string PortName)> connectedInputs = graph.Edges
            .Select(e => (e.TargetNodeId, e.TargetPort))
            .ToHashSet();

        List<ConfigInput> inputs = [];
        List<ConfigIssue> issues = [];

        foreach (GraphNode node in graph.Nodes)
        {
            NodeDescriptor? descriptor = nodeDescriptorLookup.ResolveDescriptor(node.NodeType);
            if (descriptor is null)
            {
                issues.Add(new ConfigIssue(
                    node.NodeId,
                    "node-type-not-registered",
                    $"Node type '{node.NodeType}' is not registered (node '{node.NodeId}'). Register or install the node type."));
                continue;
            }

            NodeDefaults? nodeDefaults = nodeDescriptorLookup.ResolveDefaults(node.NodeType);

            foreach (PortDescriptor port in descriptor.InputPorts)
            {
                if (connectedInputs.Contains((node.NodeId, port.Name)))
                    continue;

                if (port.TypeName == typeof(Abstractions.Types.Resources.ActivationSignal).Name)
                    continue;

                if (!typeRegistry.HasDefinition(port.TypeName))
                {
                    issues.Add(new ConfigIssue(
                        $"{node.NodeId}.{port.Name}",
                        "port-type-not-registered",
                        $"Type '{port.TypeName}' is not registered. Install the plugin providing it."));
                    continue;
                }

                TypeDefinition typeDefinition = typeRegistry.ResolveDefinition(port.TypeName);

                if (!typeDefinition.IsSurfaced)
                    continue;

                // An author-decided input surfaces when the author flagged it. When the
                // author left it unflagged, the input still surfaces if the author set a
                // value, and that value is fixed; otherwise there is nothing to emit.
                bool authorSurfaced = node.Config?.SurfacedInputs.Contains(port.Name) == true;
                bool hasAuthorValue = node.Config?.Values.ContainsKey(port.Name) == true;
                bool authorDecided = typeDefinition.IsAuthorSurfaced && !authorSurfaced;

                if (authorDecided && !hasAuthorValue)
                    continue;

                inputs.Add(CreateConfigInput(
                    node,
                    port,
                    typeDefinition,
                    nodeDefaults,
                    node.DisplayName ?? node.NodeType,
                    fixedValue: authorDecided));
            }

            foreach (ValueFieldDescriptor field in descriptor.ValueFields ?? [])
            {
                if (!typeRegistry.HasDefinition(field.TypeName))
                {
                    issues.Add(new ConfigIssue(
                        $"{node.NodeId}.{field.Name}",
                        "field-type-not-registered",
                        $"Value field type '{field.TypeName}' is not registered. Install the plugin providing it."));
                    continue;
                }

                TypeDefinition typeDefinition = typeRegistry.ResolveDefinition(field.TypeName);
                inputs.Add(CreateValueFieldConfigInput(node, field, typeDefinition));
            }
        }

        return new ExtractionOutcome(new ConfigSurface(inputs), issues);
    }

    /// <summary>Creates the config input for a node's input port.</summary>
    /// <param name="node">The node the port belongs to.</param>
    /// <param name="port">The input port.</param>
    /// <param name="typeDefinition">The port type's metadata.</param>
    /// <param name="nodeDefaults">The node's declared defaults, or null.</param>
    /// <param name="nodeDisplayName">The node's display name, falling back to the node type.</param>
    /// <param name="fixedValue">Whether the author set a value on an input the author did not surface.</param>
    /// <returns>The config input for the port. Never null.</returns>
    private static ConfigInput CreateConfigInput(
        GraphNode node,
        PortDescriptor port,
        TypeDefinition typeDefinition,
        NodeDefaults? nodeDefaults,
        string nodeDisplayName,
        bool fixedValue)
    {
        return new ConfigInput(
            $"{node.NodeId}.{port.Name}",
            node.NodeId,
            nodeDisplayName,
            port.Name,
            port.TypeName,
            typeDefinition,
            port.Required,
            ResolveNodeDefault(nodeDefaults?.Values, port.Name),
            ResolveGraphDefault(node.Config?.Values, port.Name),
            fixedValue);
    }

    /// <summary>Creates the config input for a node's value field.</summary>
    /// <remarks>
    /// A value field is not port-connected, so it always surfaces and is always present: its graph value, then
    /// its default, covers it when the profile holds no entry. A value field is never a fixed value, because
    /// the author has a row for it and can always surface it.
    /// </remarks>
    /// <param name="node">The node the field belongs to.</param>
    /// <param name="field">The value field's descriptor.</param>
    /// <param name="typeDefinition">The value field type's metadata.</param>
    /// <returns>The config input for the value field. Never null.</returns>
    private static ConfigInput CreateValueFieldConfigInput(GraphNode node, ValueFieldDescriptor field, TypeDefinition typeDefinition)
    {
        return new ConfigInput(
            $"{node.NodeId}.{field.Name}",
            node.NodeId,
            node.DisplayName ?? node.NodeType,
            field.Name,
            field.TypeName,
            typeDefinition,
            required: true,
            ResolveValueFieldDefault(field.Default),
            ResolveGraphDefault(node.Config?.Values, field.Name),
            fixedValue: false);
    }

    /// <summary>Reads a node's declared default for an input as JSON.</summary>
    /// <remarks>A node default is a CLR object; it becomes JSON at this boundary, because the config pipeline speaks JSON from here on.</remarks>
    /// <param name="values">The node's declared defaults, or null.</param>
    /// <param name="name">Input name to read.</param>
    /// <returns>The default as JSON, or null when the node declares none for the input.</returns>
    private static JsonElement? ResolveNodeDefault(IReadOnlyDictionary<string, object?>? values, string name)
    {
        if (values is not null && values.TryGetValue(name, out object? value))
            return JsonSerializer.SerializeToElement(value);

        return null;
    }

    /// <summary>Reads a value field's default as JSON.</summary>
    /// <remarks>A value field default is a CLR object; it becomes JSON at this boundary, same as a node default.</remarks>
    /// <param name="value">The value field's default.</param>
    /// <returns>The default as JSON, or null when the field declares no default.</returns>
    private static JsonElement? ResolveValueFieldDefault(object? value)
    {
        if (value is null)
            return null;

        return JsonSerializer.SerializeToElement(value);
    }

    /// <summary>Reads the graph author's default for an input.</summary>
    /// <remarks>A graph default is already JSON, because it is graph data.</remarks>
    /// <param name="values">The graph author's values, or null.</param>
    /// <param name="name">Input name to read.</param>
    /// <returns>The graph default, or null when the author set none for the input.</returns>
    private static JsonElement? ResolveGraphDefault(IReadOnlyDictionary<string, JsonElement>? values, string name)
    {
        if (values is not null && values.TryGetValue(name, out JsonElement value))
            return value;

        return null;
    }
}
