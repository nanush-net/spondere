using Spondere.Abstractions.Capabilities;
using Spondere.Client.Registries;
using Spondere.Core.Graphs;

namespace Spondere.Client.Engine.Runtime;

/// <summary>Builds the capability providers a run grants, and the snapshot one node sees.</summary>
/// <remarks>
/// An application-scoped capability is a pre-built instance stored at construction. A run-scoped capability
/// is built by its factory at construction. A node-scoped capability is built by its factory per node, when
/// the node's snapshot is taken.
/// </remarks>
internal sealed class NodeCapabilityProviders
{
    private readonly Dictionary<Type, object> _providersByInterface = [];
    private readonly Dictionary<Type, NodeCapabilityEntry> _nodeScopedEntries = [];
    private readonly NodeBinder _binder;
    private readonly GraphRunState _run;

    internal NodeCapabilityProviders(GraphRunState run, NodeBinder binder)
    {
        _binder = binder;
        _run = run;

        foreach (NodeCapabilityEntry entry in binder.AllGrantedCapabilities())
        {
            if (_providersByInterface.ContainsKey(entry.InterfaceType))
                continue;

            switch (entry.Scope)
            {
                case CapabilityScope.Application:
                    _providersByInterface[entry.InterfaceType] = entry.ApplicationInstance!;
                    break;

                case CapabilityScope.Run:
                    _providersByInterface[entry.InterfaceType] = entry.RunFactory!(run);
                    break;

                case CapabilityScope.Node:
                    _nodeScopedEntries[entry.InterfaceType] = entry;
                    break;
            }
        }
    }

    /// <summary>Builds the granted capabilities for one node's context.</summary>
    /// <param name="node">The node about to start.</param>
    /// <returns>The granted capabilities, keyed by interface. Empty when the node declares none.</returns>
    internal IReadOnlyDictionary<Type, object> ProvidersSnapshot(GraphNode node)
    {
        Dictionary<Type, object> capabilities = [];

        foreach (NodeCapabilityEntry entry in _binder.GetGrantedCapabilities(node.NodeId))
        {
            if (entry.Scope == CapabilityScope.Node)
                capabilities[entry.InterfaceType] = entry.NodeFactory!(_run, node);
            else
                capabilities[entry.InterfaceType] = _providersByInterface[entry.InterfaceType];
        }

        return capabilities;
    }
}
