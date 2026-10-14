using Spondere.Abstractions.Capabilities;
using Spondere.Core.Graphs;
using Spondere.Engine.Runtime;

namespace Spondere.Engine.Registries;

// Capability registration entry. Only the field matching Scope is populated:
// Application -> ApplicationInstance, Run -> RunFactory, Node -> NodeFactory.
internal sealed record CapabilityEntry
{
    public Type InterfaceType { get; }

    public CapabilityScope Scope { get; }

    public object? ApplicationInstance { get; }

    public Func<GraphRunState, object>? RunFactory { get; }

    public Func<GraphRunState, GraphNode, object>? NodeFactory { get; }

    public CapabilityEntry(
        Type interfaceType,
        CapabilityScope scope,
        object? applicationInstance,
        Func<GraphRunState, object>? runFactory,
        Func<GraphRunState, GraphNode, object>? nodeFactory)
    {
        InterfaceType = interfaceType;
        Scope = scope;
        ApplicationInstance = applicationInstance;
        RunFactory = runFactory;
        NodeFactory = nodeFactory;
    }
}

// Interface type -> entry. Collision is an error, never a silent override.
internal sealed class CapabilityRegistry
{
    private readonly Dictionary<Type, CapabilityEntry> _capabilities = [];

    public void RegisterApplication<T>(T instance) where T : class, ICapability
    {
        if (_capabilities.ContainsKey(typeof(T)))
            throw new InvalidOperationException($"Capability '{typeof(T).Name}' is already registered.");

        _capabilities[typeof(T)] = new CapabilityEntry(
            typeof(T),
            CapabilityScope.Application,
            applicationInstance: instance,
            runFactory: null,
            nodeFactory: null);
    }

    public void RegisterRun<T>(Func<GraphRunState, T> factory) where T : class, ICapability
    {
        if (_capabilities.ContainsKey(typeof(T)))
            throw new InvalidOperationException($"Capability '{typeof(T).Name}' is already registered.");

        _capabilities[typeof(T)] = new CapabilityEntry(
            typeof(T),
            CapabilityScope.Run,
            applicationInstance: null,
            runFactory: run => factory(run),
            nodeFactory: null);
    }

    public void RegisterNode<T>(Func<GraphRunState, GraphNode, T> factory) where T : class, ICapability
    {
        if (_capabilities.ContainsKey(typeof(T)))
            throw new InvalidOperationException($"Capability '{typeof(T).Name}' is already registered.");

        _capabilities[typeof(T)] = new CapabilityEntry(
            typeof(T),
            CapabilityScope.Node,
            applicationInstance: null,
            runFactory: null,
            nodeFactory: (run, node) => factory(run, node));
    }

    public bool TryGet(Type interfaceType, out CapabilityEntry entry) =>
        _capabilities.TryGetValue(interfaceType, out entry!);
}