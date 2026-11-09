using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;

namespace Spondere.Client.Engine.Runtime;

/// <summary>The engine's content stream: multi-channel, created on demand.</summary>
/// <remarks>
/// Channels are created the first time they are requested and kept thereafter. The engine opens the stream at
/// node start and closes it when the node completes or is cancelled.
/// </remarks>
internal sealed class ContentStream : IContentStream
{
    private readonly Dictionary<string, ContentChannel> _channels = [];

    internal ContentStream(string nodeId, string nodeType, Guid runId)
    {
        Id = Guid.NewGuid().ToString();
        NodeId = nodeId;
        NodeType = nodeType;
        RunId = runId;
    }

    /// <summary>The emitter the thinking channel reports through.</summary>
    /// <value>Set by the runtime at node start. Drives the thinking channel's first-token start event. Null before that.</value>
    internal IEventEmitter? EventEmitter { get; set; }

    /// <summary>The stream's identity.</summary>
    public string Id { get; }

    /// <summary>The id of the node the stream belongs to.</summary>
    public string NodeId { get; }

    /// <summary>The node type the stream belongs to.</summary>
    public string NodeType { get; }

    /// <summary>The id of the run the stream belongs to.</summary>
    public Guid RunId { get; }

    /// <summary>Gets a channel by kind, creating it when it does not exist.</summary>
    /// <param name="kind">Channel kind.</param>
    /// <returns>The channel for the kind. Never null.</returns>
    public IContentChannel GetChannel(string kind)
    {
        if (!_channels.TryGetValue(kind, out ContentChannel? channel))
        {
            if (kind == "thinking" && EventEmitter is not null)
            {
                Func<string, Task> onFirstToken = async token =>
                {
                    await EventEmitter.EmitAsync(
                        SemanticEventTypes.ThinkingStarted,
                        data: null,
                        contentRef: null,
                        content: null,
                        CancellationToken.None);
                };
                channel = new ContentChannel(kind, onFirstToken);
            }
            else
            {
                channel = new ContentChannel(kind);
            }

            _channels[kind] = channel;
        }

        return channel;
    }

    /// <summary>Closes every channel on the stream.</summary>
    public void Close()
    {
        foreach (ContentChannel channel in _channels.Values)
            channel.Close();
    }
}
