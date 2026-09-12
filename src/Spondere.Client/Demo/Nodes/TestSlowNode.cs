using Spondere.Abstractions;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;

namespace Spondere.Client.Demo.Nodes;

public sealed class TestSlowNode : INode
{
    public const string NodeType = "Spondere.Test.Slow";

    public NodeDescriptor Descriptor { get; } = new(
        NodeType,
        InputPorts: [new PortDescriptor("in", "Spondere.Test.Value", PortDirection.Input)],
        OutputPorts: []);

    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        // Stays in-flight until the demo host stops the run; cancellation surfaces as OperationCanceledException.
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        return NodeResult.Completed(new Dictionary<string, object?>());
    }
}