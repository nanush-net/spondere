using Spondere.Abstractions;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;

namespace Spondere.Client.Demo.Nodes;

public sealed class TestStopNode : INode
{
    public const string NodeType = "Spondere.Test.Stop";

    public NodeDescriptor Descriptor { get; } = new(
        NodeType,
        InputPorts: [new PortDescriptor("in", "Spondere.Test.Value", PortDirection.Input)],
        OutputPorts: [],
        Capabilities: [CapabilityNames.RunControl]);

    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        // Graph-authored stop: granted reach into this run's abort funnel.
        context.GetCapability<IRunControl>()?.Stop("stopped-by-stop-node");

        return Task.FromResult(NodeResult.Completed(new Dictionary<string, object?>()));
    }
}