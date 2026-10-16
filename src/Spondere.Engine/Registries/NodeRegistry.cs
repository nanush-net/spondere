using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;

namespace Spondere.Engine.Registries;

/// <summary>Holds the node types available to graphs, keyed by type name.</summary>
/// <remarks>
/// A node's type name is its CLR type name. The registry owns the type name, so a node class does not
/// declare one. Registering a type name twice is a startup error.
/// </remarks>
public sealed class NodeRegistry : INodeDescriptorLookup
{
    private readonly Dictionary<string, INode> _nodesByType = [];
    private readonly Dictionary<string, NodeDescriptor> _descriptorsByType = [];
    private readonly Dictionary<string, NodeDefaults?> _defaultsByType = [];

    /// <summary>Registers a node implementation.</summary>
    /// <param name="node">The node to register. Its CLR type name is the registered type name.</param>
    /// <exception cref="InvalidOperationException">A node is already registered under the type name.</exception>
    public void Register(INode node)
    {
        string nodeType = node.GetType().Name;

        if (_nodesByType.ContainsKey(nodeType))
            throw new InvalidOperationException($"Node type '{nodeType}' is already registered.");

        _nodesByType[nodeType] = node;
        _descriptorsByType[nodeType] = node.Descriptor;
        _defaultsByType[nodeType] = node.Defaults;
    }

    /// <summary>Resolves the node implementation for a type name.</summary>
    /// <param name="nodeType">The node type name.</param>
    /// <returns>The registered implementation. Never null.</returns>
    /// <exception cref="InvalidOperationException">No node is registered under the type name.</exception>
    public INode Resolve(string nodeType)
    {
        if (!_nodesByType.TryGetValue(nodeType, out INode? node))
            throw new InvalidOperationException($"Node type '{nodeType}' is not registered.");

        return node;
    }

    /// <summary>Reports whether a node type is registered.</summary>
    /// <param name="nodeType">The node type name.</param>
    /// <returns>True when the type name is registered; false otherwise.</returns>
    public bool Has(string nodeType) => _nodesByType.ContainsKey(nodeType);

    /// <summary>Resolves a node type's descriptor.</summary>
    /// <param name="nodeType">The node type name.</param>
    /// <returns>The descriptor, or null when the type is not registered.</returns>
    public NodeDescriptor? ResolveDescriptor(string nodeType) =>
        _descriptorsByType.GetValueOrDefault(nodeType);

    /// <summary>Gets every registered node type's descriptor.</summary>
    /// <returns>The descriptors. Empty when no node is registered. Never null.</returns>
    public IReadOnlyList<NodeDescriptor> GetAllDescriptors() =>
        _descriptorsByType.Values.ToList();

    /// <summary>Resolves a node type's declared defaults.</summary>
    /// <param name="nodeType">The node type name.</param>
    /// <returns>The defaults, or null when the type declares none or is not registered.</returns>
    public NodeDefaults? ResolveDefaults(string nodeType) =>
        _defaultsByType.GetValueOrDefault(nodeType);

    /// <summary>Gets every registered node type's name alongside its descriptor.</summary>
    /// <returns>The type name and descriptor pairs, for consumers that need both. Empty when no node is registered. Never null.</returns>
    public IReadOnlyList<(string NodeType, NodeDescriptor Descriptor)> GetAllWithTypeNames() =>
        _descriptorsByType.Select(kvp => (kvp.Key, kvp.Value)).ToList();
}
