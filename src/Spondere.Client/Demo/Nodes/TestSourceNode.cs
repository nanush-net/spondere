using Spondere.Abstractions;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;

namespace Spondere.Client.Demo.Nodes;

public sealed class TestSourceNode : INode
{
    public const string NodeType = "Spondere.Test.Source";

    public const string OutputValueA = "walking-skeleton-test-value-a";
    public const string OutputValueB = "walking-skeleton-test-value-b";

    public NodeDescriptor Descriptor { get; } = new(
        NodeType,
        InputPorts: [],
        OutputPorts: [
            new PortDescriptor("out_a", "Spondere.Test.Value", PortDirection.Output),
            new PortDescriptor("out_b", "Spondere.Test.Value", PortDirection.Output),
        ]);

    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(NodeResult.Completed(new Dictionary<string, object?>
        {
            ["out_a"] = OutputValueA,
            ["out_b"] = OutputValueB,
        }));
    }
}