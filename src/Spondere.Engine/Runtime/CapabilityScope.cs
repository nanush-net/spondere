using Spondere.Core.Graphs;
using Spondere.Engine.Registries;

namespace Spondere.Engine.Runtime;

// Per-run capability composition: one provider instance per capability,
// created by the registered factories at run start, keyed by interface for GetCapability<T>.
internal sealed class CapabilityScope
{
    private readonly Dictionary<Type, object> _providersByInterface = [];
    private readonly NodeBinder _binder;

    internal CapabilityScope(GraphRunState run, NodeBinder binder)
    {
        _binder = binder;

        foreach (CapabilityEntry entry in binder.AllGrantedCapabilities())
        {
            if (_providersByInterface.ContainsKey(entry.InterfaceType))
                continue;

            _providersByInterface[entry.InterfaceType] = entry.ProviderFactory(run);
        }
    }

    // Granted, provider-instantiated capabilities for one node's context.
    internal IReadOnlyDictionary<Type, object> ProvidersSnapshot(GraphNode node)
    {
        Dictionary<Type, object> capabilities = [];
        foreach (CapabilityEntry entry in _binder.GetGrantedCapabilities(node.NodeId))
            capabilities[entry.InterfaceType] = _providersByInterface[entry.InterfaceType];

        return capabilities;
    }
}