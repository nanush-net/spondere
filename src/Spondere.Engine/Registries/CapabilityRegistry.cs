using Spondere.Abstractions.Capabilities;
using Spondere.Core.Graphs;
using Spondere.Engine.Runtime;

namespace Spondere.Engine.Registries;

// Capability registration entry. Only the field matching Scope is populated:
// Application -> ApplicationScopedCapabilityProviderFactory, Run -> RunScopedCapabilityProviderFactory,
// Node -> NodeScopedCapabilityProviderFactory.
internal sealed record CapabilityEntry
{
    public string CapabilityName { get; }

    public Type InterfaceType { get; }

    public CapabilityScope Scope { get; }

    public object? ApplicationScopedCapabilityProviderFactory { get; }

    public Func<GraphRunState, object>? RunScopedCapabilityProviderFactory { get; }

    public Func<GraphRunState, GraphNode, object>? NodeScopedCapabilityProviderFactory { get; }

    public CapabilityEntry(
        string capabilityName,
        Type interfaceType,
        CapabilityScope scope,
        object? applicationScopedCapabilityProviderFactory,
        Func<GraphRunState, object>? runScopedCapabilityProviderFactory,
        Func<GraphRunState, GraphNode, object>? nodeScopedCapabilityProviderFactory)
    {
        CapabilityName = capabilityName;
        InterfaceType = interfaceType;
        Scope = scope;
        ApplicationScopedCapabilityProviderFactory = applicationScopedCapabilityProviderFactory;
        RunScopedCapabilityProviderFactory = runScopedCapabilityProviderFactory;
        NodeScopedCapabilityProviderFactory = nodeScopedCapabilityProviderFactory;
    }
}

// Capability name -> entry; the 1:1 name-to-interface pair lives only here,
// at the registration seam. Collision is an error, never a silent override.
internal sealed class CapabilityRegistry
{
    private readonly Dictionary<string, CapabilityEntry> _capabilities = [];

    public void RegisterApplicationScopedCapability(string capabilityName, Type interfaceType, object instance)
    {
        if (_capabilities.ContainsKey(capabilityName))
            throw new InvalidOperationException($"Capability '{capabilityName}' is already registered.");

        _capabilities[capabilityName] = new CapabilityEntry(
            capabilityName,
            interfaceType,
            CapabilityScope.Application,
            applicationScopedCapabilityProviderFactory: instance,
            runScopedCapabilityProviderFactory: null,
            nodeScopedCapabilityProviderFactory: null);
    }

    public void RegisterRunScopedCapability(string capabilityName, Type interfaceType, Func<GraphRunState, object> factory)
    {
        if (_capabilities.ContainsKey(capabilityName))
            throw new InvalidOperationException($"Capability '{capabilityName}' is already registered.");

        _capabilities[capabilityName] = new CapabilityEntry(
            capabilityName,
            interfaceType,
            CapabilityScope.Run,
            applicationScopedCapabilityProviderFactory: null,
            runScopedCapabilityProviderFactory: factory,
            nodeScopedCapabilityProviderFactory: null);
    }

    public void RegisterNodeScopedCapability(string capabilityName, Type interfaceType, Func<GraphRunState, GraphNode, object> factory)
    {
        if (_capabilities.ContainsKey(capabilityName))
            throw new InvalidOperationException($"Capability '{capabilityName}' is already registered.");

        _capabilities[capabilityName] = new CapabilityEntry(
            capabilityName,
            interfaceType,
            CapabilityScope.Node,
            applicationScopedCapabilityProviderFactory: null,
            runScopedCapabilityProviderFactory: null,
            nodeScopedCapabilityProviderFactory: factory);
    }

    public bool TryGet(string capabilityName, out CapabilityEntry entry) =>
        _capabilities.TryGetValue(capabilityName, out entry!);
}