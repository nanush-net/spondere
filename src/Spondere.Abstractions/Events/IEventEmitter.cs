namespace Spondere.Abstractions.Events;

/// <summary>Emits events onto the run's stream.</summary>
/// <remarks>
/// The engine provides the emitter on every node context; a node does not declare it. Every node can emit
/// semantic events.
/// When both a content reference and content bytes are supplied, the emitter stores the content and then
/// appends the event. The node computes the reference with <see cref="Content.ContentHasher"/> before the
/// call.
/// </remarks>
public interface IEventEmitter
{
    /// <summary>Appends one event to the run's stream.</summary>
    /// <param name="type">Event type name.</param>
    /// <param name="data">Event payload, or null when the event carries none.</param>
    /// <param name="contentRef">Reference for the event's content, or null when the event carries no content. Must equal the hash of <paramref name="content"/> when both are supplied.</param>
    /// <param name="content">Content bytes to store, or null when the event carries no content.</param>
    /// <param name="cancellationToken">Cancels the emission.</param>
    /// <returns>A task that completes when the event is appended.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    ValueTask EmitAsync(string type, object? data, string? contentRef, ReadOnlyMemory<byte>? content, CancellationToken cancellationToken);
}
