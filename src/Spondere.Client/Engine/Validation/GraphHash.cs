using System.Security.Cryptography;
using System.Text.Json;
using Spondere.Abstractions.Nodes;
using Spondere.Core.Entities;
using Spondere.Core.Graphs;

namespace Spondere.Client.Engine.Validation;

/// <summary>Computes the fingerprint a validated graph carries.</summary>
internal static class GraphHash
{
    /// <summary>Computes the graph's fingerprint.</summary>
    /// <remarks>
    /// The hash covers the ordered node and edge data, the resolved node descriptors, the archetype's projections,
    /// and its control trigger bindings. Node type names come from the graph data; the descriptor does not carry
    /// its own type name. Nodes and edges are ordered so the hash does not depend on the order they were authored
    /// in.
    /// The descriptor half covers everything about a node type that a validated graph depends on: its ports,
    /// its value fields, whether it is a trigger, and its version. A node type that gains a value field, or
    /// changes version, changes what the graph means, so a stored graph carrying the old fingerprint is
    /// revalidated instead of running against a surface validation never saw.
    /// An edge's waypoints are left out, because they route the drawing and change nothing the run depends on.
    /// Variables are covered because a rename changes the name a write records, and the set of declared variables
    /// decides which references resolve. The reference a node carries lives in its node config, which the hash
    /// leaves out with every other config value; the declarations are what the graph's meaning turns on.
    /// Projections and bindings are covered because they are what the archetype means alongside its topology:
    /// adding or dropping a projection changes which views the graph feeds, and adding, retargeting, or dropping a
    /// binding changes which control fires which node. The entry node is covered for the same reason: adding,
    /// retargeting, or dropping it changes which node the dispatcher invokes. A stored archetype whose bindings
    /// changed carries a stale fingerprint and is revalidated.
    /// </remarks>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="edges">The graph's edges.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="variables">The variables the graph declares, or null when it declares none.</param>
    /// <param name="projections">Projection ids the archetype declares, or null when it declares none.</param>
    /// <param name="controlTriggerBindings">Control trigger bindings, or null when the archetype binds none.</param>
    /// <param name="entryNodeId">The entry node's trigger node id, or null when the archetype declares none.</param>
    /// <returns>The lower-case hexadecimal SHA-256 hash of the graph's structure. Never null.</returns>
    internal static string ComputeGraphHash(
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        IReadOnlyList<VariableDeclaration>? variables,
        IReadOnlyList<string>? projections,
        ControlTriggerBindings? controlTriggerBindings,
        string? entryNodeId = null)
    {
        Dictionary<string, string> nodeTypeByNodeId = nodes.ToDictionary(n => n.NodeId, n => n.NodeType);

        object payload = new
        {
            nodes = nodes
                .OrderBy(n => n.NodeId)
                .Select(n => new { n.NodeId, n.NodeType }),
            edges = edges
                .OrderBy(e => e.SourceNodeId)
                .ThenBy(e => e.SourcePort)
                .ThenBy(e => e.TargetNodeId)
                .ThenBy(e => e.TargetPort)
                .Select(e => new { e.SourceNodeId, e.SourcePort, e.TargetNodeId, e.TargetPort, e.Order }),
            nodeDescriptors = nodeDescriptorsByNodeId
                .Where(kvp => kvp.Value is not null)
                .Select(kvp => new
                {
                    NodeType = nodeTypeByNodeId.GetValueOrDefault(kvp.Key),
                    kvp.Value!.NodeVersion,
                    kvp.Value!.IsTrigger,
                    Ports = kvp.Value!.InputPorts
                        .Select(p => new { p.Name, p.TypeName, p.Direction, p.Required })
                        .OrderBy(p => p.Name),
                    OutputPorts = kvp.Value!.OutputPorts
                        .Select(p => new { p.Name, p.TypeName })
                        .OrderBy(p => p.Name),
                    ValueFields = (kvp.Value!.ValueFields ?? [])
                        .Select(f => new { f.Name, f.TypeName })
                        .OrderBy(f => f.Name),
                })
                .Where(x => x.NodeType is not null)
                .DistinctBy(x => x.NodeType)
                .OrderBy(x => x.NodeType),
            variables = (variables ?? [])
                .OrderBy(variable => variable.VariableId)
                .Select(variable => new { variable.VariableId, variable.Name, variable.TypeName, variable.DefaultValue }),
            projections = (projections ?? [])
                .OrderBy(projectionId => projectionId),
            controlTriggerBindings = (controlTriggerBindings?.Bindings ?? [])
                .OrderBy(binding => binding.ControlId)
                .ThenBy(binding => binding.TriggerNodeId)
                .Select(binding => new { binding.ControlId, binding.TriggerNodeId }),
            entryNodeId,
        };

        byte[] json = JsonSerializer.SerializeToUtf8Bytes(payload);
        return Convert.ToHexString(SHA256.HashData(json)).ToLowerInvariant();
    }
}
