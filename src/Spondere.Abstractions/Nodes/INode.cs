using Spondere.Abstractions.Ports;

namespace Spondere.Abstractions.Nodes;

public interface INode
{
    NodeDescriptor Descriptor { get; }

    Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken);
}