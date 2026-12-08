using Spondere.Abstractions.Events;

namespace Spondere.Core.Events;

/// <summary>Reads and appends the lines of one event stream.</summary>
/// <remarks>The store is line-oriented: an event is appended as a serialized line, and a read returns lines.</remarks>
public interface IEventStreamStore
{
    /// <summary>Appends one event to a stream.</summary>
    /// <param name="eventStreamId">Id of the stream to append to.</param>
    /// <param name="envelope">The event to append.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>The appended event, carrying the sequence number the stream assigned. Never null.</returns>
    ValueTask<EventEnvelope> AppendAsync(string eventStreamId, EventEnvelope envelope, CancellationToken cancellationToken);

    /// <summary>Reads a stream's lines after a sequence number.</summary>
    /// <param name="eventStreamId">Id of the stream to read.</param>
    /// <param name="seq">Sequence number to read after.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The serialized events after <paramref name="seq"/>, in append order. Empty when the stream has no later event. Never null.</returns>
    ValueTask<IReadOnlyList<string>> ReadAfterAsync(string eventStreamId, long seq, CancellationToken cancellationToken);

    /// <summary>Reads every line of a stream.</summary>
    /// <param name="eventStreamId">Id of the stream to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The stream's serialized events, in append order. Empty when the stream holds no event. Never null.</returns>
    ValueTask<IReadOnlyList<string>> ReadAllAsync(string eventStreamId, CancellationToken cancellationToken);

    /// <summary>Reads the last line of a stream.</summary>
    /// <remarks>Reads only the tail of the tape, so the cost is independent of the stream's length.</remarks>
    /// <param name="eventStreamId">Id of the stream to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The last serialized event line, or null when the tape is empty or does not exist.</returns>
    ValueTask<string?> ReadLastAsync(string eventStreamId, CancellationToken cancellationToken);
}
