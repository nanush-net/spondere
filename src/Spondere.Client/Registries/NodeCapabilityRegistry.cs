using Spondere.Abstractions.Capabilities;
using Spondere.Client.Engine.Runtime;
using Spondere.Core.Graphs;

namespace Spondere.Client.Registries;

/// <summary>One registered capability and the provider that supplies it.</summary>
/// <remarks>Only the field matching <see cref="Scope"/> is populated.</remarks>
internal sealed record NodeCapabilityEntry
{
    /// <summary>The capability interface the entry registers.</summary>
    public Type InterfaceType { get; }

    /// <summary>The scope the capability lives at.</summary>
    public CapabilityScope Scope { get; }

    /// <summary>The pre-built instance for an application-scoped capability.</summary>
    /// <value>Set for an application-scoped capability; null otherwise.</value>
    public object? ApplicationInstance { get; }

    /// <summary>The factory that builds the instance once per run.</summary>
    /// <value>Set for a run-scoped capability; null otherwise.</value>
    public Func<GraphRunState, object>? RunFactory { get; }

    /// <summary>The factory that builds the instance once per node per run.</summary>
    /// <value>Set for a node-scoped capability; null otherwise.</value>
    public Func<GraphRunState, GraphNode, object>? NodeFactory { get; }

    /// <summary>Creates a capability entry.</summary>
    /// <param name="interfaceType">The capability interface to register.</param>
    /// <param name="scope">The scope the capability lives at.</param>
    /// <param name="applicationInstance">Pre-built instance, or null.</param>
    /// <param name="runFactory">Per-run factory, or null.</param>
    /// <param name="nodeFactory">Per-node factory, or null.</param>
    public NodeCapabilityEntry(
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

/// <summary>Maps a capability interface to the provider that supplies it.</summary>
/// <remarks>A second registration of the same interface is an error, never a silent override.</remarks>
internal sealed class NodeCapabilityRegistry
{
    private readonly Dictionary<Type, NodeCapabilityEntry> _capabilities = [];

    /// <summary>Registers an application-scoped capability.</summary>
    /// <typeparam name="T">The capability interface.</typeparam>
    /// <param name="instance">The instance every consumer shares.</param>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is already registered.</exception>
    public void RegisterApplication<T>(T instance) where T : class, INodeCapability
    {
        if (_capabilities.ContainsKey(typeof(T)))
            throw new InvalidOperationException($"Capability '{typeof(T).Name}' is already registered.");

        _capabilities[typeof(T)] = new NodeCapabilityEntry(
            typeof(T),
            CapabilityScope.Application,
            applicationInstance: instance,
            runFactory: null,
            nodeFactory: null);
    }

    /// <summary>Registers a run-scoped capability.</summary>
    /// <typeparam name="T">The capability interface.</typeparam>
    /// <param name="factory">Factory invoked once at run start to build the instance.</param>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is already registered.</exception>
    public void RegisterRun<T>(Func<GraphRunState, T> factory) where T : class, INodeCapability
    {
        if (_capabilities.ContainsKey(typeof(T)))
            throw new InvalidOperationException($"Capability '{typeof(T).Name}' is already registered.");

        _capabilities[typeof(T)] = new NodeCapabilityEntry(
            typeof(T),
            CapabilityScope.Run,
            applicationInstance: null,
            runFactory: run => factory(run),
            nodeFactory: null);
    }

    /// <summary>Registers a node-scoped capability.</summary>
    /// <typeparam name="T">The capability interface.</typeparam>
    /// <param name="factory">Factory invoked once per node per run to build the instance.</param>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is already registered.</exception>
    public void RegisterNode<T>(Func<GraphRunState, GraphNode, T> factory) where T : class, INodeCapability
    {
        if (_capabilities.ContainsKey(typeof(T)))
            throw new InvalidOperationException($"Capability '{typeof(T).Name}' is already registered.");

        _capabilities[typeof(T)] = new NodeCapabilityEntry(
            typeof(T),
            CapabilityScope.Node,
            applicationInstance: null,
            runFactory: null,
            nodeFactory: (run, node) => factory(run, node));
    }

    /// <summary>Looks up the entry for a capability interface.</summary>
    /// <param name="interfaceType">The capability interface to look up.</param>
    /// <param name="entry">The registered entry when one exists; otherwise null.</param>
    /// <returns>True when the interface is registered; false otherwise.</returns>
    public bool TryGet(Type interfaceType, out NodeCapabilityEntry entry) =>
        _capabilities.TryGetValue(interfaceType, out entry!);
}
