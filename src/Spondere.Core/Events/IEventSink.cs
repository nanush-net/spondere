using Spondere.Abstractions.Events;

namespace Spondere.Core.Events;

/// <summary>Appends events to one stream.</summary>
/// <remarks>The append-only seam the engine writes through.</remarks>
public interface IEventSink
{
    /// <summary>Appends one event.</summary>
    /// <param name="envelope">The event to append.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>The appended event, carrying the sequence number the stream assigned. Never null.</returns>
    ValueTask<EventEnvelope> AppendAsync(EventEnvelope envelope, CancellationToken cancellationToken);
}
