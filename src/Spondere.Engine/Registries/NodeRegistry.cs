using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;

namespace Spondere.Engine.Registries;

public sealed class NodeRegistry : INodeDescriptorLookup
{
    private readonly Dictionary<string, INode> _nodesByType = [];
    private readonly Dictionary<string, NodeDescriptor> _descriptorsByType = [];
    private readonly Dictionary<string, NodeDefaults?> _defaultsByType = [];

    // The node type name is derived from the CLR type. The registry is the
    // single source of truth - node classes no longer declare their own type
    // name string. Collision at registration is a startup error.
    public void Register(INode node)
    {
        string nodeType = node.GetType().Name;

        if (_nodesByType.ContainsKey(nodeType))
            throw new InvalidOperationException($"Node type '{nodeType}' is already registered.");

        _nodesByType[nodeType] = node;
        _descriptorsByType[nodeType] = node.Descriptor;
        _defaultsByType[nodeType] = node.Defaults;
    }

    public INode Resolve(string nodeType)
    {
        if (!_nodesByType.TryGetValue(nodeType, out INode? node))
            throw new InvalidOperationException($"Node type '{nodeType}' is not registered.");

        return node;
    }

    public bool Has(string nodeType) => _nodesByType.ContainsKey(nodeType);

    public NodeDescriptor? ResolveDescriptor(string nodeType) =>
        _descriptorsByType.GetValueOrDefault(nodeType);

    public IReadOnlyList<NodeDescriptor> GetAllDescriptors() =>
        _descriptorsByType.Values.ToList();

    public NodeDefaults? ResolveDefaults(string nodeType) =>
        _defaultsByType.GetValueOrDefault(nodeType);

    // Returns the type name alongside the descriptor, for consumers that need
    // both (e.g. the hub DTO mapping). The descriptor no longer carries its
    // own type name - the registry owns it.
    public IReadOnlyList<(string NodeType, NodeDescriptor Descriptor)> GetAllWithTypeNames() =>
        _descriptorsByType.Select(kvp => (kvp.Key, kvp.Value)).ToList();
}