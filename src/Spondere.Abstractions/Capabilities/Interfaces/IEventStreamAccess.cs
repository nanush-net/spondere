using Spondere.Abstractions.Events;

namespace Spondere.Abstractions.Capabilities.Interfaces;

/// <summary>Reads a run's Event Stream and resolves the content its events reference.</summary>
/// <remarks>
/// Declared as a capability on a node's descriptor. The engine creates one instance per run at run
/// start and binds it to the run's stream id; the instance lives as long as the run.
/// Reads events through the run's event stream store and content through the run's content store.
/// A failure of the backing store surfaces to the caller as the store's own exception.
/// </remarks>
public interface IEventStreamAccess : ICapability
{
    /// <summary>The stream id this access is bound to.</summary>
    /// <value>Set by the engine at run start. A node reads the run's own stream through this id.</value>
    string StreamId { get; }

    /// <summary>Reads the stream's events in append order.</summary>
    /// <remarks>
    /// The stream is read in full and filtered in memory, so every call reads the whole stream.
    /// </remarks>
    /// <param name="streamId">Stream to read. A node passes <see cref="StreamId"/>.</param>
    /// <param name="filter">Event filter. Null reads every event.</param>
    /// <param name="fromSeq">Lowest sequence number to return, inclusive. An event with no sequence number is skipped. Default 0 reads from the start.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Matching events in append order. Empty when no event matches. Never null.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    Task<IReadOnlyList<EventEnvelope>> ReadEventsAsync(
        string streamId, EventFilter? filter, int fromSeq = 0, CancellationToken cancellationToken = default);

    /// <summary>Resolves a content reference to its stored bytes.</summary>
    /// <param name="contentRef">Content reference, as carried on an event's <c>content_ref</c> field.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The stored bytes, or null when the reference is not present.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    Task<ReadOnlyMemory<byte>?> GetContentAsync(
        string contentRef, CancellationToken cancellationToken = default);
}

/// <summary>Filters the events returned by <see cref="IEventStreamAccess.ReadEventsAsync"/>.</summary>
/// <remarks>
/// Both fields are optional. Values inside one field combine with OR; set fields combine with AND, so
/// adding a field narrows the result. A null field matches every event.
/// </remarks>
public sealed record EventFilter
{
    /// <summary>Event type names to match. Null matches every event type.</summary>
    public IReadOnlyList<string>? EventTypes { get; init; }

    /// <summary>Node type names to match. Null matches every node type.</summary>
    /// <remarks>An event with no node type never matches a non-null value.</remarks>
    public IReadOnlyList<string>? NodeTypes { get; init; }
}
