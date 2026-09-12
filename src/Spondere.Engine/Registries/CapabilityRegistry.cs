using Spondere.Engine.Runtime;

namespace Spondere.Engine.Registries;

internal sealed record CapabilityEntry
{
    public string CapabilityName { get; }

    public Type InterfaceType { get; }

    public Func<GraphRunState, object> ProviderFactory { get; }

    public CapabilityEntry(string capabilityName, Type interfaceType, Func<GraphRunState, object> providerFactory)
    {
        CapabilityName = capabilityName;
        InterfaceType = interfaceType;
        ProviderFactory = providerFactory;
    }
}

// Capability name -> (interface, provider factory); the 1:1 name-to-interface pair
// lives only here, at the registration seam. Collision is an error, never a silent override.
internal sealed class CapabilityRegistry
{
    private readonly Dictionary<string, CapabilityEntry> _capabilities = [];

    public void Register(string capabilityName, Type interfaceType, Func<GraphRunState, object> providerFactory)
    {
        if (_capabilities.ContainsKey(capabilityName))
            throw new InvalidOperationException($"Capability '{capabilityName}' is already registered.");

        _capabilities[capabilityName] = new CapabilityEntry(capabilityName, interfaceType, providerFactory);
    }

    public bool TryGet(string capabilityName, out CapabilityEntry entry) =>
        _capabilities.TryGetValue(capabilityName, out entry!);
}