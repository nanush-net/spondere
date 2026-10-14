using Microsoft.Extensions.Logging;
using Spondere.Abstractions;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Core.Events;
using Spondere.Core.Graphs;

namespace Spondere.Engine.Registries;

// Binds the graph's data nodes to live INode implementations:
// resolves each node type once, caches the walk inputs (ports, granted capabilities).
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
    private readonly Dictionary<string, IReadOnlyList<PortDescriptor>> _inputPortsByNode = [];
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
    internal IReadOnlyDictionary<string, IReadOnlyList<PortDescriptor>> InputPortsByNode => _inputPortsByNode;

    internal void Bind()
    {
        foreach (GraphNode node in _nodes)
        {
            _nodesById.Add(node.NodeId, node);

            INode nodeImplementation = _nodeRegistry.Resolve(node.NodeType);
            _nodeImplementations[node.NodeId] = nodeImplementation;
            _inputPortsByNode[node.NodeId] = nodeImplementation.Descriptor.InputPorts;

            List<CapabilityEntry> granted = [];
            foreach (Type capabilityType in nodeImplementation.Descriptor.Capabilities ?? [])
            {
                // Run-start precondition. Throws for now; folds into the
                // validation report in a later step.
                if (!_capabilityRegistry.TryGet(capabilityType, out CapabilityEntry entry))
                    throw new InvalidOperationException(
                        $"Capability '{capabilityType.Name}' required by node '{node.NodeId}' has no registered provider.");

                granted.Add(entry);
            }

            _grantedCapabilities[node.NodeId] = granted;
        }
    }

    internal INode GetNodeImplementation(string nodeId) => _nodeImplementations[nodeId];

    internal IReadOnlyList<CapabilityEntry> GetGrantedCapabilities(string nodeId) => _grantedCapabilities[nodeId];

    internal IEnumerable<CapabilityEntry> AllGrantedCapabilities() =>
        _grantedCapabilities.Values.SelectMany(g => g);
}