using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Content;

namespace Spondere.Server.Inference;

// Server-side IContentStream. Single source of truth for token streaming.
// Shared append-only buffer with Monitor-based signaling. Multiple subscribers
// read from independent cursors. Buffer lives until session cleanup.
internal sealed class ServerContentStream : IContentStream
{
    private readonly List<string> _buffer = [];
    private readonly object _sync = new();
    private readonly Dictionary<string, ServerContentChannel> _channels = [];
    private bool _completed;

    internal ServerContentStream(string requestId)
    {
        Id = requestId;
        NodeId = "server";
        NodeType = "Spondere.Server";
        RunId = Guid.NewGuid();
    }

    public string Id { get; }

    public string NodeId { get; }

    public string NodeType { get; }

    public Guid RunId { get; }

    public IContentChannel GetChannel(string kind)
    {
        lock (_sync)
        {
            if (!_channels.TryGetValue(kind, out ServerContentChannel? channel))
            {
                channel = new ServerContentChannel(kind, this);
                _channels[kind] = channel;
            }

            return channel;
        }
    }

    public void Close()
    {
        // No-op - buffer lives until session cleanup.
    }

    internal void AppendLine(string line)
    {
        lock (_sync)
        {
            _buffer.Add(line);
            Monitor.PulseAll(_sync);
        }
    }

    internal void MarkCompleted()
    {
        lock (_sync)
        {
            _completed = true;
            Monitor.PulseAll(_sync);
        }
    }

    internal (List<string> lines, int newCursor, bool completed) ReadFrom(int cursor)
    {
        lock (_sync)
        {
            if (cursor < _buffer.Count)
            {
                List<string> lines = _buffer.GetRange(cursor, _buffer.Count - cursor);
                return (lines, _buffer.Count, _completed);
            }

            return (new List<string>(), cursor, _completed);
        }
    }

    internal void WaitForData(int cursor, TimeSpan timeout)
    {
        lock (_sync)
        {
            while (cursor >= _buffer.Count && !_completed)
            {
                if (!Monitor.Wait(_sync, timeout))
                    return;
            }
        }
    }
}