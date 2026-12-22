using System.Collections.Generic;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Policy;
using Spondere.Abstractions.Tools;
using Spondere.Client.Registries;
using Spondere.Core.Entities;
using Spondere.Core.Graphs;
using Spondere.Core.Persistence;

namespace Spondere.Client.Policy;

/// <summary>Reads the provided tools an archetype's graph declares.</summary>
/// <remarks>
/// A node declares a provided tool on its descriptor. The graph of an archetype therefore names the tools the
/// instance needs. The tool policy gather treats the graph as the source of truth: a provided tool the instance
/// has no stored rule for takes its declared default, and a locked provided tool ignores stored rules entirely.
/// </remarks>
public sealed class NodeProvidedToolPolicy
{
    private readonly IEntityStore<Instance> _instances;
    private readonly IEntityStore<Archetype> _archetypes;
    private readonly NodeRegistry _nodeRegistry;

    /// <summary>Creates the provider over the stores and the node registry.</summary>
    /// <param name="instances">The instance store, used to resolve an instance's archetype.</param>
    /// <param name="archetypes">The archetype store, used to read the graph.</param>
    /// <param name="nodeRegistry">The node registry, used to resolve node descriptors by type name.</param>
    public NodeProvidedToolPolicy(
        IEntityStore<Instance> instances,
        IEntityStore<Archetype> archetypes,
        NodeRegistry nodeRegistry)
    {
        _instances = instances;
        _archetypes = archetypes;
        _nodeRegistry = nodeRegistry;
    }

    /// <summary>Reads the provided tools declared by the graph of an archetype.</summary>
    /// <remarks>
    /// Walks the graph's nodes and collects the declared provided tools in graph order. A node whose type is
    /// not registered is skipped. When one tool is declared more than once, the strictest declared rule wins and
    /// the declaration is not overridable if any declaration says so; the position is the first declaration's.
    /// </remarks>
    /// <param name="archetypeId">The archetype whose graph declares the tools.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The provided tools, in first-declaration order. Empty when the graph provides none. Never null.</returns>
    /// <exception cref="InvalidOperationException">The archetype does not exist.</exception>
    public async Task<IReadOnlyList<NodeProvidedToolDeclaration>> GetProvidedToolsAsync(string archetypeId, CancellationToken cancellationToken)
    {
        Archetype? archetype = await _archetypes.ReadAsync(archetypeId, cancellationToken).AsTask();
        if (archetype is null)
            throw new InvalidOperationException($"Archetype '{archetypeId}' does not exist.");

        Dictionary<string, int> positions = new(StringComparer.Ordinal);
        List<NodeProvidedToolDeclaration> provided = [];

        foreach (GraphNode node in archetype.Graph.Nodes)
        {
            NodeDescriptor? descriptor = _nodeRegistry.ResolveDescriptor(node.NodeType);
            if (descriptor?.ProvidedTools is not { Count: > 0 } providedTools)
                continue;

            foreach (NodeProvidedToolDeclaration declaration in providedTools)
            {
                if (!positions.TryGetValue(declaration.ToolName, out int index))
                {
                    positions[declaration.ToolName] = provided.Count;
                    provided.Add(declaration);
                    continue;
                }

                provided[index] = Merge(provided[index], declaration);
            }
        }

        return provided;
    }

    /// <summary>Reads the provided tools for the archetype an instance was built from.</summary>
    /// <param name="instanceId">The instance whose provided tools to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The provided tools. Empty when the instance's graph provides none. Never null.</returns>
    /// <exception cref="InvalidOperationException">The instance does not exist.</exception>
    public async Task<IReadOnlyList<NodeProvidedToolDeclaration>> GetProvidedToolsForInstanceAsync(string instanceId, CancellationToken cancellationToken)
    {
        Instance? instance = await _instances.ReadAsync(instanceId, cancellationToken).AsTask();
        if (instance is null)
            throw new InvalidOperationException($"Instance '{instanceId}' does not exist.");

        return await GetProvidedToolsAsync(instance.ArchetypeRef, cancellationToken);
    }

    /// <summary>Merges two declarations of the same tool: strictest rule wins, and not-overridable wins.</summary>
    private static NodeProvidedToolDeclaration Merge(NodeProvidedToolDeclaration existing, NodeProvidedToolDeclaration incoming) =>
        existing with
        {
            DefaultRule = (PolicyRuleType)Math.Max((int)existing.DefaultRule, (int)incoming.DefaultRule),
            UserOverridable = existing.UserOverridable && incoming.UserOverridable
        };
}
