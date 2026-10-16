using System.Text.Json;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;
using Spondere.Core.Config;
using Spondere.Core.Graphs;

namespace Spondere.Config;

/// <summary>Walks a graph and reads the config surface its nodes declare.</summary>
/// <remarks>
/// The walk produces the config surface for the inputs it can resolve, and a keyed issue for each state it
/// cannot classify. An unregistered node type is reported as an issue so contract misuse reports instead of
/// crashing. Extraction is not gated by graph validation.
/// An input a graph edge targets is not config-surfaced: a port value wins over a config value. An
/// unconnected input surfaces when its type surfaces itself, or when the graph author flagged it.
/// A registered type that config cannot provide, because it supports neither a pool nor a free-form value,
/// stays a canvas port and is never config-surfaced. A port whose type is not registered is reported as an
/// issue and skipped as an input; the user installs the type provider, and the input is never dropped
/// silently.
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

                if (!typeDefinition.SupportsPool && !typeDefinition.SupportsFreeForm)
                    continue;

                if (typeDefinition.Surfacing == Surfacing.Auto
                    || node.Config?.SurfacedInputs.Contains(port.Name) == true)
                {
                    inputs.Add(CreateConfigInput(node, port, typeDefinition, nodeDefaults, node.DisplayName ?? node.NodeType));
                }
            }
        }

        return new ExtractionOutcome(new ConfigSurface(inputs), issues);
    }

    private static ConfigInput CreateConfigInput(GraphNode node, PortDescriptor port, TypeDefinition typeDefinition, NodeDefaults? nodeDefaults, string nodeDisplayName)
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
            ResolveGraphDefault(node.Config?.Values, port.Name));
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
