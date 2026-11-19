using System.Text;
using Spondere.Abstractions.Content;

namespace Spondere.Client.Engine.Runtime;

/// <summary>One named channel of a content stream.</summary>
/// <remarks>
/// Tokens accumulate in order. Writing a token raises the token-written event for the projection's stream
/// binding.
/// Closing a channel is idempotent: the close event is raised once.
/// </remarks>
internal sealed class ContentChannel : IContentChannel
{
    private readonly StringBuilder _content = new();
    private bool _closed;

    internal ContentChannel(string kind)
    {
        Kind = kind;
    }

    /// <summary>The channel's kind.</summary>
    public string Kind { get; }

    /// <summary>Every token written to the channel, concatenated in write order.</summary>
    /// <value>Empty when no token was written.</value>
    public string Content => _content.ToString();

    /// <summary>Writes one token to the channel.</summary>
    /// <param name="token">Token to append.</param>
    public void WriteToken(string token)
    {
        _content.Append(token);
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
