using System.Text.Json;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;
using Spondere.Core.Config;
using Spondere.Core.Graphs;

namespace Spondere.Config;

// Walks an ArchetypeGraph and produces an ExtractionOutcome (D-GE-009):
// the ConfigSurface for resolved inputs, keyed issues (D-CS-030) for states
// the walk could not classify. Port wins over config (D-GE-010); unconnected
// resource types are auto-surfaced (L3, D-GE-015); unconnected payload types
// are surfaced if flagged in NodeConfig.SurfacedInputs (L2, D-GE-011). A
// registered type that config cannot provide (neither pool nor free-form,
// D-GE-057) is port-only - never config-surfaced. A port whose type has no
// TypeDefinition is emitted as an issue ("port-type-not-registered") and
// skipped as an input - the user must install the type provider; it is
// never silently dropped.
// An unregistered node type is surfaced as an issue so contract misuse
// reports instead of crashing. Extraction is not gated by graph validation
// (D-CS-043). (D-GE-059: takes ArchetypeGraph, not ValidatedGraph)
internal static class ConfigSurfaceExtractor
{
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
                // Only validated graphs reach Extract. Surfaced as an issue so contract misuse reports clearly instead of crashing.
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

                // D-GE-033: the activation placeholder carries no data and is
                // never registered - skip before the definition lookup, which
                // would otherwise report it as port-type-not-registered.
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

                // A type config cannot provide is port-only: neither pool nor
                // free-form, so the profile has no way to supply a value. It
                // stays a canvas port and is never config-surfaced, even when
                // auto or flagged (D-GE-057: the two booleans are the type's
                // config-capability).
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

    // Node defaults are CLR objects (the authoring API). Convert to JsonElement
    // at this boundary - the config pipeline speaks JSON from here on.
    private static JsonElement? ResolveNodeDefault(IReadOnlyDictionary<string, object?>? values, string name)
    {
        if (values is not null && values.TryGetValue(name, out object? value))
            return JsonSerializer.SerializeToElement(value);

        return null;
    }

    // Graph defaults are already JsonElement (graph data, D-GE-001).
    private static JsonElement? ResolveGraphDefault(IReadOnlyDictionary<string, JsonElement>? values, string name)
    {
        if (values is not null && values.TryGetValue(name, out JsonElement value))
            return value;

        return null;
    }
}