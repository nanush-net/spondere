using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;

namespace Spondere.Abstractions.Capabilities.Interfaces;

/// <summary>Carries a node's live displayable content on named channels.</summary>
/// <remarks>
/// Declared as a capability on a node's descriptor and granted per node per run. The node passes the
/// stream to the producer that writes tokens; the node does not write tokens itself.
/// The stream is multi-channel: a channel exists per kind, for example "response", "thinking", or
/// "tool_call", and is created on first request.
/// The thinking channel emits the <see cref="SemanticEventTypes.ThinkingStarted"/> event on the node's
/// behalf when it receives its first token, so a node that declares this capability declares that event
/// on its surface.
/// The engine opens the stream at node start and closes it when the node completes or is cancelled.
/// </remarks>
public interface IContentStream : ICapability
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

    /// <summary>Gets a channel by kind, creating it when it does not exist.</summary>
    /// <param name="kind">Channel kind. A stream holds one channel per kind.</param>
    /// <returns>The channel for the kind. Never null; a channel with no written tokens reports empty content.</returns>
    IContentChannel GetChannel(string kind);

    /// <summary>Closes every channel on the stream.</summary>
    void Close();
}
