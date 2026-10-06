namespace Spondere.Abstractions.Content;

// Named sub-channel of an IContentStream. The dispatcher writes tokens here;
// the projection's stream-binding layer subscribes via TokenWritten.
public interface IContentChannel
{
    string Kind { get; }

    // All tokens written to this channel, concatenated in order. Lets a node
    // read the partial content it streamed when a run aborts or fails before
    // the inference completes (no completion event will carry it).
    string Content { get; }

    Task WriteTokenAsync(string token);

    void Close();

    event Action<string>? TokenWritten;

    event Action? Closed;
}