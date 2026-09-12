using Spondere.Abstractions;

using Spondere.Abstractions.Nodes;

namespace Spondere.Engine.Registries;

internal sealed class NodeRegistry
{
    private readonly Dictionary<string, INode> _nodesByType = [];

    // Graphs are data: the descriptor stores the type name,
    // the live INode binds only at materialize time through this registry.
    public void Register(INode node)
    {
        if (_nodesByType.ContainsKey(node.Descriptor.NodeType))
            throw new InvalidOperationException($"Node type '{node.Descriptor.NodeType}' is already registered.");

        _nodesByType[node.Descriptor.NodeType] = node;
    }

    public INode Resolve(string nodeType)
    {
        if (!_nodesByType.TryGetValue(nodeType, out INode? node))
            throw new InvalidOperationException($"Node type '{nodeType}' is not registered.");

        return node;
    }

    public bool Has(string nodeType) => _nodesByType.ContainsKey(nodeType);
}