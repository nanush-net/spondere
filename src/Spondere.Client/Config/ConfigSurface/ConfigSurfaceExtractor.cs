using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Projections;
using Spondere.Abstractions.Types;
using Spondere.Client.Registries;
using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Graphs;

namespace Spondere.Client.Config;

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
/// A value field follows the same surfacing rule as a port: the author flags it, and a type that surfaces
/// itself always does. The one difference is that a value field has no edge, so the profile is its only route -
/// when nothing resolves, the runtime falls back to the field's declared default. A value field whose type is
/// not registered is reported as an issue and skipped.
/// The activation placeholder carries no data and is never registered, so it is skipped before the
/// definition lookup.
/// An input on a node an archetype control trigger binding claims carries that claim. A trigger node has one
/// binding, so a node a projection input control fires is not bound through the trigger catalog: its inputs
/// need no profile value and its pool is never consulted. The input still surfaces, carrying the claim, so an
/// author can see why it takes no value and gets it back when the binding is dropped.
/// </remarks>
internal static class ConfigSurfaceExtractor
{
    /// <summary>Extracts an archetype's config surface.</summary>
    /// <remarks>
    /// The surface depends on the archetype, not only on its graph: a control trigger binding claims a node's
    /// inputs, which changes what needs a value. The signature now enforces it.
    /// </remarks>
    /// <param name="archetype">The archetype whose graph is walked and whose bindings and projections claim inputs.</param>
    /// <param name="nodeRegistry">Lookup for node descriptors and defaults.</param>
    /// <param name="graphTypeRegistry">Registry the port types resolve against.</param>
    /// <param name="controlsByProjectionId">Control descriptors keyed by projection id, or null when the caller has no registry.</param>
    /// <returns>The extracted surface and every issue raised. Never null.</returns>
    public static ConfigSurfaceExtractionResult Extract(
        Archetype archetype,
        NodeRegistry nodeRegistry,
        GraphTypeRegistry graphTypeRegistry,
        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>>? controlsByProjectionId)
    {
        HashSet<(string NodeId, string PortName)> connectedInputs = archetype.Graph.Edges
            .Select(e => (e.TargetNodeId, e.TargetPort))
            .ToHashSet();

        IReadOnlyDictionary<string, ControlTriggerBindingClaim> claimsByNodeId =
            ResolveClaimsByNodeId(archetype.ControlTriggerBindings, archetype.Projections, controlsByProjectionId);

        List<ConfigInput> inputs = [];
        List<ConfigIssue> issues = [];

        foreach (GraphNode node in archetype.Graph.Nodes)
        {
            NodeDescriptor? descriptor = nodeRegistry.ResolveDescriptor(node.NodeType);
            if (descriptor is null)
            {
                issues.Add(new ConfigIssue(
                    node.NodeId,
                    "node-type-not-registered",
                    $"Node '{NodeLabel.Of(node)}' has type '{node.NodeType}', which is not registered. Register or install the node type."));
                continue;
            }

            NodeDefaults? nodeDefaults = nodeRegistry.ResolveDefaults(node.NodeType);
            claimsByNodeId.TryGetValue(node.NodeId, out ControlTriggerBindingClaim? claim);

            foreach (PortDescriptor port in descriptor.InputPorts)
            {
                if (connectedInputs.Contains((node.NodeId, port.Name)))
                    continue;

                if (port.TypeName == typeof(Abstractions.Types.Resources.ActivationSignal).Name)
                    continue;

                if (!graphTypeRegistry.HasDefinition(port.TypeName))
                {
                    issues.Add(new ConfigIssue(
                        $"{node.NodeId}.{port.Name}",
                        "port-type-not-registered",
                        $"Type '{port.TypeName}' is not registered. Install the plugin providing it."));
                    continue;
                }

                GraphTypeDefinition graphTypeDefinition = graphTypeRegistry.ResolveDefinition(port.TypeName);

                if (!graphTypeDefinition.IsSurfaced)
                    continue;

                // A graph-only input takes the same route a graph-only value field does: the graph
                // value alone, resolved as fixed, and nothing emitted without one.
                if (graphTypeDefinition.IsGraphOnly)
                {
                    if (node.Config?.Values.ContainsKey(port.Name) != true)
                        continue;

                    inputs.Add(CreateConfigInput(
                        node,
                        port,
                        graphTypeDefinition,
                        nodeDefaults,
                        node.DisplayName ?? node.NodeType,
                        fixedValue: true,
                        claim));
                    continue;
                }

                // An author-decided input surfaces when the author flagged it. When the
                // author left it unflagged, the input still surfaces if the author set a
                // value, and that value is fixed; otherwise there is nothing to emit.
                bool authorSurfaced = node.Config?.SurfacedInputs.Contains(port.Name) == true;
                bool hasAuthorValue = node.Config?.Values.ContainsKey(port.Name) == true;
                bool authorDecided = graphTypeDefinition.IsAuthorSurfaced && !authorSurfaced;

                if (authorDecided && !hasAuthorValue)
                    continue;

                inputs.Add(CreateConfigInput(
                    node,
                    port,
                    graphTypeDefinition,
                    nodeDefaults,
                    node.DisplayName ?? node.NodeType,
                    fixedValue: authorDecided,
                    claim));
            }

            foreach (ValueFieldDescriptor field in descriptor.ValueFields ?? [])
            {
                if (!graphTypeRegistry.HasDefinition(field.TypeName))
                {
                    issues.Add(new ConfigIssue(
                        $"{node.NodeId}.{field.Name}",
                        "field-type-not-registered",
                        $"Value field type '{field.TypeName}' is not registered. Install the plugin providing it."));
                    continue;
                }

                GraphTypeDefinition graphTypeDefinition = graphTypeRegistry.ResolveDefinition(field.TypeName);

                // A graph-only field belongs to the graph alone, so the graph value is its only
                // route and it resolves as a fixed value. With no graph value the field's
                // declared default applies at the node, so there is nothing to emit.
                if (graphTypeDefinition.IsGraphOnly)
                {
                    if (node.Config?.Values.ContainsKey(field.Name) != true)
                        continue;

                    inputs.Add(CreateValueFieldConfigInput(
                        node, field, graphTypeDefinition, fixedValue: true, claim));
                    continue;
                }

                // A value field follows the same rule as a port: the author flags it to surface
                // it. Unflagged with no value set, there is nothing to emit; unflagged with a
                // value, the value is fixed and needs a route to the node. The one difference is
                // that a value field has no edge, so the node falls back to the field's declared
                // default when nothing resolves - that fallback is the runtime's, not this walk's.
                bool fieldSurfaced = node.Config?.SurfacedInputs.Contains(field.Name) == true;
                bool hasFieldValue = node.Config?.Values.ContainsKey(field.Name) == true;
                bool fieldAuthorDecided = graphTypeDefinition.IsAuthorSurfaced && !fieldSurfaced;

                if (fieldAuthorDecided && !hasFieldValue)
                    continue;

                inputs.Add(CreateValueFieldConfigInput(
                    node,
                    field,
                    graphTypeDefinition,
                    fixedValue: fieldAuthorDecided,
                    claim));
            }
        }

        return new ConfigSurfaceExtractionResult(new ConfigSurface(inputs), issues);
    }

    /// <summary>Resolves the trigger node each control trigger binding claims, keyed by node id.</summary>
    /// <remarks>
    /// A binding whose control id does not resolve to exactly one declared projection claims nothing: the
    /// resolution is the defect the author acts on, and an unresolved binding must not silently take a node's
    /// config away. A node claimed twice keeps its claim, so the surface does not change with binding order.
    /// </remarks>
    /// <param name="controlTriggerBindings">The archetype's control trigger bindings, or null when it binds none.</param>
    /// <param name="projections">Projection ids the archetype declares, or null when it declares none.</param>
    /// <param name="controlsByProjectionId">Control descriptors keyed by projection id, or null when the caller has no registry.</param>
    /// <returns>The claim per claimed node id. Empty when nothing is claimed. Never null.</returns>
    private static IReadOnlyDictionary<string, ControlTriggerBindingClaim> ResolveClaimsByNodeId(
        ControlTriggerBindings? controlTriggerBindings,
        IReadOnlyList<string>? projections,
        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>>? controlsByProjectionId)
    {
        Dictionary<string, ControlTriggerBindingClaim> claimsByNodeId = [];

        if (controlTriggerBindings is null || controlsByProjectionId is null)
            return claimsByNodeId;

        foreach (ControlTriggerBinding binding in controlTriggerBindings.Bindings)
        {
            IReadOnlyList<(string ProjectionId, ProjectionControlDescriptor Descriptor)> declaring =
                GetDeclaredProjectionControls(binding.ControlId, projections, controlsByProjectionId);

            if (declaring.Count != 1)
                continue;

            claimsByNodeId[binding.TriggerNodeId] =
                new ControlTriggerBindingClaim(declaring[0].ProjectionId, binding.ControlId);
        }

        return claimsByNodeId;
    }

    /// <summary>Resolves the declared projections whose definition declares a control id.</summary>
    /// <remarks>
    /// Only projections the archetype declares are searched: a control declared by a projection the archetype
    /// does not use is not available to bind. A projection id the registry does not know contributes no control,
    /// so an archetype naming an unregistered projection finds no descriptor for its bindings.
    /// </remarks>
    /// <param name="controlId">The control id to resolve.</param>
    /// <param name="projections">Projection ids the archetype declares, or null when it declares none.</param>
    /// <param name="controlsByProjectionId">Control descriptors keyed by projection id.</param>
    /// <returns>Every declaring projection and its descriptor. Empty when none declares the control.</returns>
    internal static IReadOnlyList<(string ProjectionId, ProjectionControlDescriptor Descriptor)> GetDeclaredProjectionControls(
        string controlId,
        IReadOnlyList<string>? projections,
        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>> controlsByProjectionId)
    {
        List<(string ProjectionId, ProjectionControlDescriptor Descriptor)> declaring = [];

        foreach (string projectionId in projections ?? [])
        {
            if (!controlsByProjectionId.TryGetValue(projectionId, out IReadOnlyList<ProjectionControlDescriptor>? controls))
                continue;

            foreach (ProjectionControlDescriptor descriptor in controls)
            {
                if (descriptor.Id == controlId)
                    declaring.Add((projectionId, descriptor));
            }
        }

        return declaring;
    }

    /// <summary>Creates the config input for a node's input port.</summary>
    /// <param name="node">The node the port belongs to.</param>
    /// <param name="port">The input port.</param>
    /// <param name="graphTypeDefinition">The port type's metadata.</param>
    /// <param name="nodeDefaults">The node's declared defaults, or null.</param>
    /// <param name="nodeDisplayName">The node's display name, falling back to the node type.</param>
    /// <param name="fixedValue">Whether the author set a value on an input the author did not surface.</param>
    /// <param name="controlBinding">The control that claims the node, or null when nothing claims it.</param>
    /// <returns>The config input for the port. Never null.</returns>
    private static ConfigInput CreateConfigInput(
        GraphNode node,
        PortDescriptor port,
        GraphTypeDefinition graphTypeDefinition,
        NodeDefaults? nodeDefaults,
        string nodeDisplayName,
        bool fixedValue,
        ControlTriggerBindingClaim? controlBinding)
    {
        return new ConfigInput(
            $"{node.NodeId}.{port.Name}",
            node.NodeId,
            nodeDisplayName,
            port.Name,
            port.TypeName,
            graphTypeDefinition,
            port.Required,
            ResolveNodeDefault(nodeDefaults?.Values, port.Name),
            ResolveGraphDefault(node.Config?.Values, port.Name),
            fixedValue,
            controlBinding);
    }

    /// <summary>Creates the config input for a node's value field.</summary>
    /// <remarks>
    /// A value field is not port-connected, so the profile is its only route: its graph value covers it when the
    /// profile holds no entry, and the field's declared default covers it when the graph sets none either. A
    /// value field is required because a node reads it, and it always has a default, so a required value field
    /// is always satisfiable.
    /// </remarks>
    /// <param name="node">The node the field belongs to.</param>
    /// <param name="field">The value field's descriptor.</param>
    /// <param name="graphTypeDefinition">The value field type's metadata.</param>
    /// <param name="fixedValue">Whether the author set a value on a field the author did not surface.</param>
    /// <param name="controlBinding">The control that claims the node, or null when nothing claims it.</param>
    /// <returns>The config input for the value field. Never null.</returns>
    private static ConfigInput CreateValueFieldConfigInput(
        GraphNode node,
        ValueFieldDescriptor field,
        GraphTypeDefinition graphTypeDefinition,
        bool fixedValue,
        ControlTriggerBindingClaim? controlBinding)
    {
        return new ConfigInput(
            $"{node.NodeId}.{field.Name}",
            node.NodeId,
            node.DisplayName ?? node.NodeType,
            field.Name,
            field.TypeName,
            graphTypeDefinition,
            required: true,
            ResolveValueFieldDefault(field.Default),
            ResolveGraphDefault(node.Config?.Values, field.Name),
            fixedValue,
            controlBinding);
    }

    /// <summary>Reads a node's declared default for an input as JSON.</summary>
    /// <remarks>A node default is a CLR object; it becomes JSON at this boundary, because the config pipeline speaks JSON from here on.</remarks>
    /// <param name="values">The node's declared defaults, or null.</param>
    /// <param name="name">Input name to read.</param>
    /// <returns>The default as JSON, or null when the node declares none for the input.</returns>
    private static JsonElement? ResolveNodeDefault(IReadOnlyDictionary<string, object?>? values, string name)
    {
        if (values is not null && values.TryGetValue(name, out object? value))
            return JsonSerializer.SerializeToElement(value, SpondereJson.Options);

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

        return JsonSerializer.SerializeToElement(value, SpondereJson.Options);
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
