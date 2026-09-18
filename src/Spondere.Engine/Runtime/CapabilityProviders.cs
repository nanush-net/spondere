using Spondere.Abstractions.Capabilities;
using Spondere.Core.Graphs;
using Spondere.Engine.Registries;

namespace Spondere.Engine.Runtime;

// Per-run capability composition: provider instances created by registered
// factories at run start, keyed by interface for GetCapability<T>.
// Application-scoped: pre-built instance, stored at construction.
// Run-scoped: factory invoked at construction, stored.
// Node-scoped: factory invoked per-node in ProvidersSnapshot.
internal sealed class CapabilityProviders
{
    private readonly Dictionary<Type, object> _providersByInterface = [];
    private readonly Dictionary<Type, CapabilityEntry> _nodeScopedEntries = [];
    private readonly NodeBinder _binder;
    private readonly GraphRunState _run;

    internal CapabilityProviders(GraphRunState run, NodeBinder binder)
    {
        _binder = binder;
        _run = run;

        foreach (CapabilityEntry entry in binder.AllGrantedCapabilities())
        {
            if (_providersByInterface.ContainsKey(entry.InterfaceType))
                continue;

            switch (entry.Scope)
            {
                case CapabilityScope.Application:
                    _providersByInterface[entry.InterfaceType] = entry.ApplicationScopedCapabilityProviderFactory!;
                    break;

                case CapabilityScope.Run:
                    _providersByInterface[entry.InterfaceType] = entry.RunScopedCapabilityProviderFactory!(run);
                    break;

                case CapabilityScope.Node:
                    _nodeScopedEntries[entry.InterfaceType] = entry;
                    break;
            }
        }
    }

    // Granted, provider-instantiated capabilities for one node's context.
    internal IReadOnlyDictionary<Type, object> ProvidersSnapshot(GraphNode node)
    {
        Dictionary<Type, object> capabilities = [];

        foreach (CapabilityEntry entry in _binder.GetGrantedCapabilities(node.NodeId))
        {
            if (entry.Scope == CapabilityScope.Node)
                capabilities[entry.InterfaceType] = entry.NodeScopedCapabilityProviderFactory!(_run, node);
            else
                capabilities[entry.InterfaceType] = _providersByInterface[entry.InterfaceType];
        }

        return capabilities;
    }
}