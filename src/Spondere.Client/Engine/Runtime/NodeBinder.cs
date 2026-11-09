using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Nodes;
using Spondere.Client.Engine.Registries;
using Spondere.Client.Config.Registries;
using Spondere.Core.Events;
using Spondere.Core.Graphs;

namespace Spondere.Client.Engine.Runtime;

/// <summary>Binds a graph's nodes to live node implementations and caches what each node needs at walk time.</summary>
/// <remarks>
/// Each node type is resolved once. The binder caches, per node, the implementation, the descriptor, the
/// declared defaults, and the granted capabilities.
/// </remarks>
internal sealed class NodeBinder
{
    private readonly IEventSink _eventSink;
    private readonly ILoggerFactory _loggerFactory;
    private readonly IReadOnlyList<GraphNode> _nodes;
    private readonly IReadOnlyList<GraphEdge> _edges;
    private readonly NodeRegistry _nodeRegistry;
    private readonly CapabilityRegistry _capabilityRegistry;

    private readonly Dictionary<string, GraphNode> _nodesById = [];
    private readonly Dictionary<string, INode> _nodeImplementations = [];
    private readonly Dictionary<string, NodeDescriptor> _descriptorsByNode = [];
    private readonly Dictionary<string, NodeDefaults?> _defaultsByNode = [];
    private readonly Dictionary<string, List<CapabilityEntry>> _grantedCapabilities = [];

    internal NodeBinder(
        IEventSink eventSink,
        ILoggerFactory loggerFactory,
        IReadOnlyList<GraphNode> nodes,
        IReadOnlyList<GraphEdge> edges,
        NodeRegistry nodeRegistry,
        CapabilityRegistry capabilityRegistry)
    {
        _eventSink = eventSink;
        _loggerFactory = loggerFactory;
        _nodes = nodes;
        _edges = edges;
        _nodeRegistry = nodeRegistry;
        _capabilityRegistry = capabilityRegistry;
    }

    internal IEventSink EventSink => _eventSink;
    internal ILoggerFactory LoggerFactory => _loggerFactory;

    internal IReadOnlyDictionary<string, GraphNode> NodesById => _nodesById;
    internal IReadOnlyDictionary<string, NodeDescriptor> DescriptorsByNode => _descriptorsByNode;
    internal IReadOnlyDictionary<string, NodeDefaults?> DefaultsByNode => _defaultsByNode;

    /// <summary>Resolves every node in the graph and caches its implementation, descriptor, defaults, and granted capabilities.</summary>
    /// <exception cref="InvalidOperationException">A node type is not registered, or a capability a node requires has no registered provider.</exception>
    internal void Bind()
    {
        foreach (GraphNode node in _nodes)
        {
            _nodesById.Add(node.NodeId, node);

            INode nodeImplementation = _nodeRegistry.Resolve(node.NodeType);
            _nodeImplementations[node.NodeId] = nodeImplementation;
            _descriptorsByNode[node.NodeId] = nodeImplementation.Descriptor;
            _defaultsByNode[node.NodeId] = nodeImplementation.Defaults;

            List<CapabilityEntry> granted = [];
            foreach (Type capabilityType in nodeImplementation.Descriptor.Capabilities ?? [])
            {
                if (!_capabilityRegistry.TryGet(capabilityType, out CapabilityEntry entry))
                    throw new InvalidOperationException(
                        $"Capability '{capabilityType.Name}' required by node '{node.NodeId}' has no registered provider.");

                granted.Add(entry);
            }

            _grantedCapabilities[node.NodeId] = granted;
        }
    }

    /// <summary>Gets the node implementation bound to a node.</summary>
    /// <param name="nodeId">The node's id.</param>
    /// <returns>The bound implementation. Never null.</returns>
    internal INode GetNodeImplementation(string nodeId) => _nodeImplementations[nodeId];

    /// <summary>Gets the capabilities granted to a node.</summary>
    /// <param name="nodeId">The node's id.</param>
    /// <returns>The granted capability entries. Empty when the node declares none.</returns>
    internal IReadOnlyList<CapabilityEntry> GetGrantedCapabilities(string nodeId) => _grantedCapabilities[nodeId];

    /// <summary>Gets every capability granted anywhere in the graph.</summary>
    /// <returns>The granted entries across all nodes, in node order. May hold the same interface more than once.</returns>
    internal IEnumerable<CapabilityEntry> AllGrantedCapabilities() =>
        _grantedCapabilities.Values.SelectMany(g => g);
}
