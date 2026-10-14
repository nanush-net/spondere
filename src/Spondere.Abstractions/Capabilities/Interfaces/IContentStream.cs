using Spondere.Abstractions.Content;

namespace Spondere.Abstractions.Capabilities.Interfaces;

// Descriptor-declared capability for nodes that produce live displayable content.
// Multi-channel: GetChannel("response"), GetChannel("thinking"), GetChannel("tool_call").
// The inference dispatcher is the producer - the node passes the stream to the dispatcher.
// Identity: id + node-id + node-type + run-id + loop_context.
// Lifecycle: open at node start, close at node complete/cancel.
public interface IContentStream : ICapability
{
    string Id { get; }

    string NodeId { get; }

    string NodeType { get; }

    Guid RunId { get; }

    IContentChannel GetChannel(string kind);

    void Close();
}