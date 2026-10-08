using Spondere.Abstractions;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;

namespace Spondere.Engine.Registries;

public sealed class NodeRegistry : INodeDescriptorLookup
{
    private readonly Dictionary<string, INode> _nodesByType = [];
    private readonly Dictionary<string, NodeDescriptor> _descriptorsByType = [];
    private readonly Dictionary<string, NodeDefaults?> _defaultsByType = [];

    // Graphs are data: the descriptor stores the type name,
    // the live INode binds only at materialize time through this registry.
    // Descriptor and defaults are cached at registration so lookups never
    // touch the node instance.
    public void Register(INode node)
    {
        if (_nodesByType.ContainsKey(node.Descriptor.NodeType))
            throw new InvalidOperationException($"Node type '{node.Descriptor.NodeType}' is already registered.");

        _nodesByType[node.Descriptor.NodeType] = node;
        _descriptorsByType[node.Descriptor.NodeType] = node.Descriptor;
        _defaultsByType[node.Descriptor.NodeType] = node.Defaults;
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
}