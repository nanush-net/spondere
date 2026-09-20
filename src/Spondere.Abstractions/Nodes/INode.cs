using Spondere.Abstractions.Ports;

namespace Spondere.Abstractions.Nodes;

public interface INode
{
    NodeDescriptor Descriptor { get; }

    // D-GE-058: node author's default values for free-form inputs.
    // Null when the node has no defaults.
    NodeDefaults? Defaults { get; }

    Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken);
}