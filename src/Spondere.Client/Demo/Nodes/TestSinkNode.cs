using Spondere.Abstractions;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;

namespace Spondere.Client.Demo.Nodes;

public sealed class TestSinkNode : INode
{
    public const string NodeType = "Spondere.Test.Sink";

    public NodeDescriptor Descriptor { get; } = new(
        NodeType,
        InputPorts: [
            new PortDescriptor("in_a", "Spondere.Test.Value", PortDirection.Input, ConvergenceSemantics.And),
            new PortDescriptor("in_b", "Spondere.Test.Value", PortDirection.Input, ConvergenceSemantics.And),
        ],
        OutputPorts: []);

    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(NodeResult.Completed(new Dictionary<string, object?>()));
    }
}