using Spondere.Abstractions.Content;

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

    public string Id { get; }

    public string NodeId { get; }

    public string NodeType { get; }

    public Guid RunId { get; }

    public IContentChannel GetChannel(string kind)
    {
        if (!_channels.TryGetValue(kind, out ContentChannel? channel))
        {
            channel = new ContentChannel(kind);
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