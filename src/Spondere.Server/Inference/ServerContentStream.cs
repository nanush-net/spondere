using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Content;

namespace Spondere.Server.Inference;

/// <summary>The server's content stream: a shared append-only buffer of output lines.</summary>
/// <remarks>
/// The single source of truth for token streaming on the server. Several subscribers read the buffer from
/// independent cursors, and each is signalled when a line arrives. The buffer lives until the session is
/// cleaned up, so it outlives a disconnected client.
/// </remarks>
internal sealed class ServerContentStream : IContentStream
{
    private readonly List<string> _buffer = [];
    private readonly object _sync = new();
    private readonly Dictionary<string, ServerContentChannel> _channels = [];
    private volatile bool _completed;

    internal ServerContentStream(string requestId)
    {
        Id = requestId;
        NodeId = "server";
        NodeType = "Spondere.Server";
        RunId = Guid.NewGuid();
    }

    /// <summary>The stream's identity.</summary>
    public string Id { get; }

    /// <summary>The id of the node the stream belongs to.</summary>
    /// <value>Always "server"; the stream is not bound to a graph node.</value>
    public string NodeId { get; }

    /// <summary>The node type the stream belongs to.</summary>
    /// <value>Always "Spondere.Server".</value>
    public string NodeType { get; }

    /// <summary>The id of the run the stream belongs to.</summary>
    public Guid RunId { get; }

    /// <summary>Gets a channel by kind, creating it when it does not exist.</summary>
    /// <param name="kind">Channel kind.</param>
    /// <returns>The channel for the kind. Never null.</returns>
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

    /// <summary>The stream's finished state.</summary>
    /// <value>True once <see cref="MarkCompleted"/> has run. <see cref="Close"/> is a no-op; the buffer outlives it.</value>
    public bool IsClosed => _completed;

    /// <summary>Does nothing; the buffer lives until the session is cleaned up.</summary>
    public void Close()
    {
    }

    /// <summary>Appends one output line to the buffer and signals every subscriber.</summary>
    /// <param name="line">The line to append.</param>
    internal void AppendLine(string line)
    {
        lock (_sync)
        {
            _buffer.Add(line);
            Monitor.PulseAll(_sync);
        }
    }

    /// <summary>Marks the buffer complete and signals every subscriber.</summary>
    internal void MarkCompleted()
    {
        lock (_sync)
        {
            _completed = true;
            Monitor.PulseAll(_sync);
        }
    }

    /// <summary>Reads the buffer from a cursor onward.</summary>
    /// <param name="cursor">Position to read from.</param>
    /// <returns>The lines after the cursor, the cursor advanced past them, and whether the buffer is complete.</returns>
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

    /// <summary>Waits until the buffer holds a line after a cursor, or the buffer completes.</summary>
    /// <remarks>Returns when the timeout elapses even if no line arrived.</remarks>
    /// <param name="cursor">Position to wait past.</param>
    /// <param name="timeout">Maximum time to wait.</param>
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
