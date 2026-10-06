using System.Text;
using System.Text.Json;
using Spondere.Abstractions.Content;

namespace Spondere.Server.Inference;

// Server-side IContentChannel. Serializes tokens as newline-delimited JSON
// lines and appends to the shared buffer via ServerContentStream.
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

    public string Kind => _kind;

    public string Content => _content.ToString();

    public Task WriteTokenAsync(string token)
    {
        _content.Append(token);
        string line = JsonSerializer.Serialize(new { token, channel = _kind });
        _stream.AppendLine(line);
        return Task.CompletedTask;
    }

    public void Close()
    {
        // No-op - stream manages lifecycle.
    }

    public event Action<string>? TokenWritten { add { } remove { } }

    public event Action? Closed { add { } remove { } }
}