namespace Spondere.Abstractions.Content;

/// <summary>One named channel of an <see cref="Capabilities.Interfaces.IContentStream"/>.</summary>
/// <remarks>
/// The producer writes tokens to the channel; a consumer subscribes to <see cref="TokenWritten"/> for
/// live delivery. A node reads <see cref="Content"/> to recover what streamed when a run ends before a
/// completion event carries the content.
/// </remarks>
public interface IContentChannel
{
    /// <summary>The channel's kind.</summary>
    /// <value>The kind the channel was requested by.</value>
    string Kind { get; }

    /// <summary>Every token written to the channel, concatenated in write order.</summary>
    /// <value>Empty when no token was written.</value>
    string Content { get; }

    /// <summary>Writes one token to the channel.</summary>
    /// <param name="token">Token to append. Order of arrival is the order of <see cref="Content"/>.</param>
    Task WriteTokenAsync(string token);

    /// <summary>Closes the channel.</summary>
    void Close();

    /// <summary>Raised after a token is written.</summary>
    /// <remarks>Receives the written token. No handler is required.</remarks>
    event Action<string>? TokenWritten;

    /// <summary>Raised when the channel closes.</summary>
    event Action? Closed;
}
