using System.Text;
using Spondere.Abstractions.Content;

namespace Spondere.Client.Engine.Runtime;

/// <summary>One named channel of a content stream.</summary>
/// <remarks>
/// Tokens accumulate in order. Writing a token raises the token-written event for the projection's stream
/// binding. An optional callback runs once, before that event, on the first token; the stream uses it to
/// report that a thinking trace started.
/// Closing a channel is idempotent: the close event is raised once.
/// </remarks>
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

    /// <summary>The channel's kind.</summary>
    public string Kind { get; }

    /// <summary>Every token written to the channel, concatenated in write order.</summary>
    /// <value>Empty when no token was written.</value>
    public string Content => _content.ToString();

    /// <summary>Writes one token to the channel.</summary>
    /// <param name="token">Token to append.</param>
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

    /// <summary>Closes the channel.</summary>
    /// <remarks>Idempotent: a second call raises nothing.</remarks>
    public void Close()
    {
        if (_closed)
            return;

        _closed = true;
        Closed?.Invoke();
    }

    /// <summary>Raised after a token is written.</summary>
    public event Action<string>? TokenWritten;

    /// <summary>Raised when the channel closes.</summary>
    public event Action? Closed;
}
