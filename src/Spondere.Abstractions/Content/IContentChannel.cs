namespace Spondere.Abstractions.Content;

// Named sub-channel of an IContentStream. The dispatcher writes tokens here;
// the projection's stream-binding layer subscribes via TokenWritten.
public interface IContentChannel
{
    string Kind { get; }

    void WriteToken(string token);

    void Close();

    event Action<string>? TokenWritten;

    event Action? Closed;
}