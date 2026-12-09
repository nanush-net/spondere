using Spondere.Abstractions.Content;

namespace Spondere.Abstractions.Capabilities.Interfaces;

/// <summary>Carries a node's live displayable content on named channels.</summary>
/// <remarks>
/// Declared as a capability on a node's descriptor and granted per node per run. The node passes the
/// stream to the producer that writes tokens; the node does not write tokens itself.
/// The stream is multi-channel: a channel exists per kind, for example "response", "thinking", or
/// "tool_call", and is created on first request.
/// A channel's tokens reach the projection's live state through its stream binding, which creates the item it
/// targets when no event has yet done so.
/// The engine opens the stream at node start and closes it when the node completes or is cancelled.
/// </remarks>
public interface IContentStream : INodeCapability
{
    /// <summary>The stream's identity.</summary>
    /// <value>Unique per stream. Never null.</value>
    string Id { get; }

    /// <summary>The id of the node the stream belongs to.</summary>
    /// <value>Set by the engine at node start.</value>
    string NodeId { get; }

    /// <summary>The node type the stream belongs to.</summary>
    /// <value>Set by the engine at node start.</value>
    string NodeType { get; }

    /// <summary>The id of the run the stream belongs to.</summary>
    /// <value>Set by the engine at node start.</value>
    Guid RunId { get; }

    /// <summary>The stream's finished state.</summary>
    /// <value>True once the stream can never write again: <see cref="Close"/> has run, or the implementation completed. Channel content is final from then on.</value>
    bool IsClosed { get; }

    /// <summary>Gets a channel by kind, creating it when it does not exist.</summary>
    /// <param name="kind">Channel kind. A stream holds one channel per kind.</param>
    /// <returns>The channel for the kind. Never null; a channel with no written tokens reports empty content.</returns>
    IContentChannel GetChannel(string kind);

    /// <summary>Closes every channel on the stream.</summary>
    void Close();
}
