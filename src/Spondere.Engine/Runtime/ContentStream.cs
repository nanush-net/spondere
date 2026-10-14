using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;

namespace Spondere.Engine.Runtime;

// Engine-side IContentStream implementation. Multi-channel,
// create-on-demand. Lifecycle: open at node start, close at node complete/cancel.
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

    // Set by GraphRuntime at node start. Drives the thinking channel's
    // first-token ThinkingStarted emission.
    internal IEventEmitter? EventEmitter { get; set; }

    public string Id { get; }

    public string NodeId { get; }

    public string NodeType { get; }

    public Guid RunId { get; }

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

    public void Close()
    {
        foreach (ContentChannel channel in _channels.Values)
            channel.Close();
    }
}
