using Spondere.Abstractions.Content;

namespace Spondere.Abstractions.Events;

/// <summary>Emits events onto the run's stream.</summary>
/// <remarks>
/// The engine provides the emitter on every node context; a node does not declare it. Every node can emit
/// semantic events.
/// When content entries are supplied, the emitter stores each entry's content bytes in the content store and
/// appends the event with the entries' references and type metadata. The node constructs
/// <see cref="ContentEntry"/> records with the factory methods, which compute the reference before emission.
/// </remarks>
public interface IEventEmitter
{
    /// <summary>Appends one event to the run's stream.</summary>
    /// <param name="type">Event type name.</param>
    /// <param name="data">Event payload, or null when the event carries none.</param>
    /// <param name="contentEntries">Content entries to attach, or null when the event carries no content. Each entry carries its reference, media type, file format, and payload (text or bytes). Unless <paramref name="storeContent"/> is false, the emitter stores each entry's content and appends the event with references and type metadata only — no bytes on the tape.</param>
    /// <param name="cancellationToken">Cancels the emission.</param>
    /// <param name="storeContent">True to store each entry's content before appending the event; false to attach the references without storing (the content is already in the store).</param>
    /// <returns>A task that completes when the event is appended.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    ValueTask EmitAsync(string type, object? data, IReadOnlyList<ContentEntry>? contentEntries, CancellationToken cancellationToken, bool storeContent = true);
}
