using System.Collections.Generic;
using System.Linq;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Policy;
using Spondere.Abstractions.Tools;
using Spondere.Client.Registries;
using Spondere.Core.Entities;
using Spondere.Core.Graphs;
using Spondere.Core.Persistence;
using Spondere.Core.Policy;

namespace Spondere.Client.Policy;

/// <summary>Reads the provided tools an archetype's graph declares and seeds them into an instance's tool policy.</summary>
/// <remarks>
/// A node declares a provided tool on its descriptor. The graph of an archetype therefore names the tools the
/// instance needs. Seeding writes a rule for each provided tool the store holds none for, so the tool
/// participates in the same policy system as user tools. Existing rules are never overwritten.
/// </remarks>
public sealed class NodeProvidedToolPolicy
{
    private readonly IEntityStore<Instance> _instances;
    private readonly IEntityStore<Archetype> _archetypes;
    private readonly NodeRegistry _nodeRegistry;
    private readonly IPolicyStore<ToolRule> _toolPolicyStore;

    /// <summary>Creates the provider over the stores and the node registry.</summary>
    /// <param name="instances">The instance store, used to resolve an instance's archetype.</param>
    /// <param name="archetypes">The archetype store, used to read the graph.</param>
    /// <param name="nodeRegistry">The node registry, used to resolve node descriptors by type name.</param>
    /// <param name="toolPolicyStore">The tool policy store the seeded rules are written to.</param>
    public NodeProvidedToolPolicy(
        IEntityStore<Instance> instances,
        IEntityStore<Archetype> archetypes,
        NodeRegistry nodeRegistry,
        IPolicyStore<ToolRule> toolPolicyStore)
    {
        _instances = instances;
        _archetypes = archetypes;
        _nodeRegistry = nodeRegistry;
        _toolPolicyStore = toolPolicyStore;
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

    /// <summary>Seeds the instance's tool policy store with the provided tools' declared rules.</summary>
    /// <remarks>
    /// Writes one rule per provided tool that has none, leaving existing rules untouched. The full set of rules
    /// is written as one write. The rule written for a tool is its declared <see cref="NodeProvidedToolDeclaration.DefaultRule"/>.
    /// </remarks>
    /// <param name="instanceId">The instance to seed.</param>
    /// <param name="archetypeId">The archetype the instance was built from.</param>
    /// <param name="cancellationToken">Cancels the read and the write.</param>
    public async Task SeedInstanceRulesAsync(string instanceId, string archetypeId, CancellationToken cancellationToken)
    {
        IReadOnlyList<NodeProvidedToolDeclaration> provided = await GetProvidedToolsAsync(archetypeId, cancellationToken);
        IReadOnlyList<ToolRule> existing = await _toolPolicyStore.ReadAsync(instanceId, cancellationToken);

        Dictionary<string, PolicyRuleType> rules = existing.ToDictionary(rule => rule.ToolName, rule => rule.PolicyRule, StringComparer.Ordinal);

        bool changed = false;
        foreach (NodeProvidedToolDeclaration declaration in provided)
        {
            if (rules.ContainsKey(declaration.ToolName))
                continue;

            rules[declaration.ToolName] = declaration.DefaultRule;
            changed = true;
        }

        if (changed)
            await _toolPolicyStore.WriteAsync(
                instanceId,
                rules.Select(pair => new ToolRule(pair.Key, pair.Value)).ToList(),
                cancellationToken);
    }

    /// <summary>Merges two declarations of the same tool: strictest rule wins, and not-overridable wins.</summary>
    private static NodeProvidedToolDeclaration Merge(NodeProvidedToolDeclaration existing, NodeProvidedToolDeclaration incoming) =>
        existing with
        {
            DefaultRule = (PolicyRuleType)Math.Max((int)existing.DefaultRule, (int)incoming.DefaultRule),
            UserOverridable = existing.UserOverridable && incoming.UserOverridable
        };
}
