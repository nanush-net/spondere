using Spondere.Abstractions;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;

namespace Spondere.Client.Demo.Nodes;

public sealed class TestMiddleNode : INode
{
    public const string NodeType = "Spondere.Test.Middle";

    public NodeDescriptor Descriptor { get; } = new(
        NodeType,
        InputPorts: [
            new PortDescriptor("in", "Spondere.Test.Value", PortDirection.Input),
            new PortDescriptor("misc", "Spondere.Test.Number", PortDirection.Input),
        ],
        OutputPorts: [new PortDescriptor("out", "Spondere.Test.Value", PortDirection.Output)]);

    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(NodeResult.Completed(new Dictionary<string, object?>
        {
            ["out"] = "middle-pass-through",
        }));
    }
}