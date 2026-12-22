using Spondere.Core.Entities;

namespace Spondere.Client.Services.Entities;

public sealed partial class EntityService // Event Streams
{
    /// <summary>Lists event streams, optionally filtered by instance and project.</summary>
    /// <param name="instanceRef">Instance reference to filter by, or null to leave it unfiltered.</param>
    /// <param name="projectRef">Project reference to filter by, or null to leave it unfiltered.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The matching streams. Empty when none match. Never null.</returns>
    public Task<IReadOnlyList<EventStream>> ListEventStreamsAsync(
        string? instanceRef,
        string? projectRef,
        CancellationToken cancellationToken) =>
        _eventStreamService.ListAsync(instanceRef, projectRef, cancellationToken);

    /// <summary>Reads an event stream's metadata by id.</summary>
    /// <param name="id">Id of the stream to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The stream, or null when it does not exist, as a concurrent archive leaves it.</returns>
    public Task<EventStream?> GetEventStreamAsync(string id, CancellationToken cancellationToken) =>
        _eventStreamService.ReadAsync(id, cancellationToken);

    /// <summary>Creates an event stream.</summary>
    /// <remarks>The server mints the id and performs the compound creation of the metadata entity, the tape, and the stream-created event.</remarks>
    /// <param name="name">The stream's display name.</param>
    /// <param name="instanceRef">Id of the instance the stream relates to.</param>
    /// <param name="projectRef">Id of the project the stream belongs to.</param>
    /// <param name="cancellationToken">Cancels the create.</param>
    /// <returns>The created stream. Never null.</returns>
    public async Task<EventStream> CreateEventStreamAsync(
        string name,
        string instanceRef,
        string projectRef,
        CancellationToken cancellationToken)
    {
        EventStream stream = await _eventStreamService.CreateAsync(
            name, instanceRef, projectRef, cancellationToken);

        OnEntityCreated?.Invoke(stream);
        return stream;
    }

    /// <summary>Renames an event stream, preserving its instance and project references.</summary>
    /// <param name="eventStreamId">Id of the stream to rename.</param>
    /// <param name="name">The new display name.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The renamed stream, or null when it no longer exists, as a concurrent archive leaves it.</returns>
    public async Task<EventStream?> RenameEventStreamAsync(
        string eventStreamId,
        string name,
        CancellationToken cancellationToken)
    {
        EventStream? renamed = await _eventStreamService.RenameAsync(eventStreamId, name, cancellationToken);
        if (renamed is not null)
            OnEventStreamRenamed?.Invoke(renamed);
        return renamed;
    }

    /// <summary>Saves an event stream's pane arrangement.</summary>
    /// <remarks>
    /// The arrangement is view state the user set, so it is written to the stream entity rather than kept beside it.
    /// No event is raised: the browser that saved it already shows it, and a second browser picking up a stale
    /// arrangement is rare enough to leave until a notifier exists.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream to update.</param>
    /// <param name="paneLayout">The arrangement as an opaque JSON string, or null to clear it.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The updated stream, or null when it no longer exists, as a concurrent archive leaves it.</returns>
    public Task<EventStream?> UpdateEventStreamPaneLayoutAsync(
        string eventStreamId,
        string? paneLayout,
        CancellationToken cancellationToken)
        => _eventStreamService.UpdatePaneLayoutAsync(eventStreamId, paneLayout, cancellationToken);

    /// <summary>Sets a stream's unread flag.</summary>
    /// <remarks>Raises the unread-changed event so browsers can merge the flag into the roster.</remarks>
    /// <param name="eventStreamId">Id of the stream to update.</param>
    /// <param name="unread">The flag to set.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The updated stream, or null when it no longer exists, as a concurrent archive leaves it.</returns>
    public async Task<EventStream?> SetStreamUnreadAsync(
        string eventStreamId,
        bool unread,
        CancellationToken cancellationToken)
    {
        EventStream? updated = await _eventStreamService.SetUnreadAsync(eventStreamId, unread, cancellationToken);
        if (updated is not null)
            OnEventStreamUnreadChanged?.Invoke(updated);
        return updated;
    }

    /// <summary>Archives an event stream's metadata entity and its tape.</summary>
    /// <remarks>Both files move to the archive mirror, so nothing is removed. Raises the stream-deleted event so the roster can drop it.</remarks>
    /// <param name="eventStreamId">Id of the stream to archive.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>True when the entity was archived; false when it did not exist.</returns>
    public async Task<bool> ArchiveEventStreamAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        bool archived = await _eventStreamService.ArchiveAsync(eventStreamId, cancellationToken);
        if (archived)
            OnEventStreamDeleted?.Invoke(eventStreamId);
        return archived;
    }
}
