using Spondere.Abstractions;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;

namespace Spondere.Client.Demo.Nodes;

public sealed class TestFailingNode : INode
{
    public const string NodeType = "Spondere.Test.Failing";

    public NodeDescriptor Descriptor { get; } = new(
        NodeType,
        InputPorts: [new PortDescriptor("in", "Spondere.Test.Value", PortDirection.Input)],
        OutputPorts: [new PortDescriptor("out", "Spondere.Test.Value", PortDirection.Output)]);

    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        return Task.FromResult(NodeResult.Failed("test-failure"));
    }
}