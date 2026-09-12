using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Nodes;
using Spondere.Client.Demo.Nodes;
using Spondere.Core.Graphs;
using Spondere.Engine.Registries;
using Spondere.Engine.Runtime;

namespace Spondere.Client.Demo;

internal sealed record DemoGraph(IReadOnlyList<GraphNode> Nodes, IReadOnlyList<GraphEdge> Edges, string EntryNodeId);

internal static class TestGraph
{
    public static DemoGraph BuildWalk(NodeRegistry nodeRegistry, CapabilityRegistry capabilityRegistry)
    {
        RegisterAll(nodeRegistry, capabilityRegistry);

        var nodes = new List<GraphNode>
        {
            new("source-1", TestSourceNode.NodeType),
            new("middle-1", TestMiddleNode.NodeType),
            new("middle-2", TestMiddleNode.NodeType),
            new("sink-1", TestSinkNode.NodeType),
        };

        var edges = new List<GraphEdge>
        {
            new("source-1", "out_a", "middle-1", "in"),
            new("source-1", "out_b", "middle-2", "in"),
            new("middle-1", "out", "sink-1", "in_a"),
            new("middle-2", "out", "sink-1", "in_b"),
        };

        return new DemoGraph(nodes, edges, "source-1");
    }

    public static DemoGraph BuildFailure(NodeRegistry nodeRegistry, CapabilityRegistry capabilityRegistry)
    {
        RegisterAll(nodeRegistry, capabilityRegistry);

        var nodes = new List<GraphNode>
        {
            new("source-1", TestSourceNode.NodeType),
            new("failing-1", TestFailingNode.NodeType),
            new("middle-1", TestMiddleNode.NodeType),
            new("sink-1", TestSinkNode.NodeType),
        };

        var edges = new List<GraphEdge>
        {
            new("source-1", "out_a", "failing-1", "in"),
            new("source-1", "out_b", "middle-1", "in"),
            new("middle-1", "out", "sink-1", "in_a"),
        };

        return new DemoGraph(nodes, edges, "source-1");
    }

    public static DemoGraph BuildAbort(NodeRegistry nodeRegistry, CapabilityRegistry capabilityRegistry)
    {
        RegisterAll(nodeRegistry, capabilityRegistry);

        var nodes = new List<GraphNode>
        {
            new("trigger-1", TestSourceNode.NodeType), // fires on trigger invocation (entry node, no connected inputs)
            new("stop-1", TestStopNode.NodeType),
            new("slow-1", TestSlowNode.NodeType),
        };

        var edges = new List<GraphEdge>
        {
            new("trigger-1", "out_a", "stop-1", "in"),
            new("trigger-1", "out_b", "slow-1", "in"),
        };

        return new DemoGraph(nodes, edges, "trigger-1");
    }

    public static DemoGraph BuildHostStop(NodeRegistry nodeRegistry, CapabilityRegistry capabilityRegistry)
    {
        RegisterAll(nodeRegistry, capabilityRegistry);

        var nodes = new List<GraphNode>
        {
            new("trigger-1", TestSourceNode.NodeType), // fires on trigger invocation (entry node, no connected inputs)
            new("slow-1", TestSlowNode.NodeType),
        };

        var edges = new List<GraphEdge>
        {
            new("trigger-1", "out_a", "slow-1", "in"),
        };

        return new DemoGraph(nodes, edges, "trigger-1");
    }

    public static DemoGraph BuildInvalid(NodeRegistry nodeRegistry, CapabilityRegistry capabilityRegistry)
    {
        RegisterAll(nodeRegistry, capabilityRegistry);

        var nodes = new List<GraphNode>
        {
            new("source-1", TestSourceNode.NodeType),
            new("middle-1", TestMiddleNode.NodeType),
            new("sink-1", TestSinkNode.NodeType),
        };

        var edges = new List<GraphEdge>
        {
            new("source-1", "out_a", "middle-1", "misc"), // Value -> Number: type mismatch on purpose
            new("source-1", "out_b", "middle-1", "in"),
            new("middle-1", "out", "sink-1", "in_a"),
        };

        return new DemoGraph(nodes, edges, "source-1");
    }

    // Single registration point per registry: graph nodes here, capability there.
    private static void RegisterAll(NodeRegistry nodeRegistry, CapabilityRegistry capabilityRegistry)
    {
        nodeRegistry.Register(new TestSourceNode());
        nodeRegistry.Register(new TestMiddleNode());
        nodeRegistry.Register(new TestSinkNode());
        nodeRegistry.Register(new TestFailingNode());
        nodeRegistry.Register(new TestSlowNode());
        nodeRegistry.Register(new TestStopNode());

        capabilityRegistry.Register(
            CapabilityNames.RunControl,
            typeof(IRunControl),
            run => new RunControlProvider(run));
    }
}