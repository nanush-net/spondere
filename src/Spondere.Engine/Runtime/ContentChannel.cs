using System.Text;
using Spondere.Abstractions.Content;

namespace Spondere.Engine.Runtime;

// Named sub-channel of ContentStream. StringBuilder accumulates tokens.
// WriteTokenAsync fires TokenWritten for projection stream-binding. An optional
// onFirstToken callback runs once, before TokenWritten, on the first token - the
// ContentStream uses it to emit ThinkingStarted for the thinking channel.
internal sealed class ContentChannel : IContentChannel
{
    private readonly StringBuilder _content = new();
    private readonly Func<string, Task>? _onFirstToken;
    private bool _firstTokenHandled;
    private bool _closed;

    internal ContentChannel(string kind, Func<string, Task>? onFirstToken = null)
    {
        Kind = kind;
        _onFirstToken = onFirstToken;
    }

    public string Kind { get; }

    public string Content => _content.ToString();

    public async Task WriteTokenAsync(string token)
    {
        _content.Append(token);

        if (!_firstTokenHandled)
        {
            _firstTokenHandled = true;

            if (_onFirstToken is not null)
                await _onFirstToken(token);
        }

        TokenWritten?.Invoke(token);
    }

    public void Close()
    {
        if (_closed)
            return;

        _closed = true;
        Closed?.Invoke();
    }

    public event Action<string>? TokenWritten;

    public event Action? Closed;
}
