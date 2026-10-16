using System.Text;
using System.Text.Json;
using Spondere.Abstractions.Content;

namespace Spondere.Server.Inference;

/// <summary>One channel of a server content stream.</summary>
/// <remarks>
/// A token is serialized as a newline-delimited JSON line carrying the token and the channel kind, then
/// appended to the stream's shared buffer.
/// The channel holds no subscription state of its own; the stream owns the buffer's lifetime, so closing the
/// channel does nothing.
/// </remarks>
internal sealed class ServerContentChannel : IContentChannel
{
    private readonly string _kind;
    private readonly ServerContentStream _stream;
    private readonly StringBuilder _content = new();

    internal ServerContentChannel(string kind, ServerContentStream stream)
    {
        _kind = kind;
        _stream = stream;
    }

    /// <summary>The channel's kind.</summary>
    public string Kind => _kind;

    /// <summary>Every token written to the channel, concatenated in write order.</summary>
    /// <value>Empty when no token was written.</value>
    public string Content => _content.ToString();

    /// <summary>Writes one token to the channel.</summary>
    /// <param name="token">Token to append.</param>
    /// <returns>A completed task; the token is appended to the buffer synchronously.</returns>
    public Task WriteTokenAsync(string token)
    {
        _content.Append(token);
        string line = JsonSerializer.Serialize(new { token, channel = _kind });
        _stream.AppendLine(line);
        return Task.CompletedTask;
    }

    /// <summary>Does nothing; the stream owns the buffer's lifetime.</summary>
    public void Close()
    {
    }

    /// <summary>Never raised on the server; a subscriber reads the buffer instead.</summary>
    public event Action<string>? TokenWritten { add { } remove { } }

    /// <summary>Never raised on the server; a subscriber reads the buffer instead.</summary>
    public event Action? Closed { add { } remove { } }
}
