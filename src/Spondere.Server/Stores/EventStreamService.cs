using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Spondere.Core;
using Spondere.Abstractions.Events;
using Spondere.Core.Entities;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>Owns event stream lifecycle on the server.</summary>
/// <remarks>
/// Creation is one compound act: mint the id, persist the stream's metadata entity, create its tape store, and
/// write the stream-created event as the tape's first event. The tape is a consequence of the stream existing,
/// not a second birth, so the stream-created event is written at creation time rather than lazily on the first
/// append.
/// Atomicity is best-effort: the metadata entity is persisted first as the birth record, and a failure to
/// initialize the tape deletes the entity and propagates the error.
/// Tape stores are cached per user and stream id.
/// </remarks>
internal sealed class EventStreamService
{
    private readonly EventSequencer _sequencer;
    private readonly StoreRegistry _storeRegistry;
    private readonly ServerDataLayout _layout;
    private readonly ILogger<EventStreamService> _logger;
    private readonly ConcurrentDictionary<(string user, string eventStreamId), FileEventStreamStore> _tapeStores = new();

    public EventStreamService(
        EventSequencer sequencer,
        StoreRegistry storeRegistry,
        ServerDataLayout layout,
        ILogger<EventStreamService> logger)
    {
        _sequencer = sequencer;
        _storeRegistry = storeRegistry;
        _layout = layout;
        _logger = logger;
    }

    /// <summary>Creates a stream: its metadata entity, its tape, and its first event.</summary>
    /// <param name="userId">Id of the user the stream belongs to.</param>
    /// <param name="name">The stream's display name.</param>
    /// <param name="instanceRef">The instance the stream relates to, or null.</param>
    /// <param name="cancellationToken">Cancels the creation.</param>
    /// <returns>The created stream. Never null.</returns>
    /// <exception cref="Exception">Tape initialization failed. The metadata entity is deleted before the error propagates.</exception>
    internal async ValueTask<EventStream> CreateAsync(
        string userId,
        string name,
        string? instanceRef,
        CancellationToken cancellationToken)
    {
        string eventStreamId = Guid.NewGuid().ToString("N");
        EventStream eventStream = new(eventStreamId, name, instanceRef);

        IEntityStore<EventStream> entityStore = _storeRegistry.GetEventStreamStore(userId);
        await entityStore.CreateAsync(eventStream, cancellationToken);

        try
        {
            FileEventStreamStore tapeStore = GetOrAddTapeStore(userId, eventStreamId);
            await tapeStore.InitializeAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Failed to initialize event stream tape for {EventStreamId} (user {UserId}). Cleaning up entity.",
                eventStreamId,
                userId);

            _tapeStores.TryRemove((userId, eventStreamId), out _);
            await entityStore.DeleteAsync(eventStreamId, cancellationToken);
            throw;
        }

        return eventStream;
    }

    /// <summary>Reads a stream's metadata.</summary>
    /// <param name="userId">Id of the user the stream belongs to.</param>
    /// <param name="eventStreamId">Id of the stream to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The stream, or null when it does not exist.</returns>
    internal ValueTask<EventStream?> ReadAsync(string userId, string eventStreamId, CancellationToken cancellationToken)
    {
        return _storeRegistry.GetEventStreamStore(userId).ReadAsync(eventStreamId, cancellationToken);
    }

    /// <summary>Renames a stream.</summary>
    /// <remarks>Reads the metadata entity, changes its name, and writes it back, preserving every other field.</remarks>
    /// <param name="userId">Id of the user the stream belongs to.</param>
    /// <param name="eventStreamId">Id of the stream to rename.</param>
    /// <param name="name">The new display name.</param>
    /// <param name="cancellationToken">Cancels the rename.</param>
    /// <returns>The renamed stream, or null when the stream does not exist, as a concurrent delete leaves it.</returns>
    internal async ValueTask<EventStream?> RenameAsync(
        string userId,
        string eventStreamId,
        string name,
        CancellationToken cancellationToken)
    {
        IEntityStore<EventStream> entityStore = _storeRegistry.GetEventStreamStore(userId);
        EventStream? existing = await entityStore.ReadAsync(eventStreamId, cancellationToken);

        if (existing is null)
            return null;

        EventStream renamed = new(existing.Id, name, existing.InstanceRef, existing.PaneLayout);
        return await entityStore.UpdateAsync(renamed, cancellationToken);
    }

    /// <summary>Saves a stream's pane arrangement.</summary>
    /// <remarks>Reads the metadata entity, replaces its pane layout, and writes it back, preserving every other field.</remarks>
    /// <param name="userId">Id of the user the stream belongs to.</param>
    /// <param name="eventStreamId">Id of the stream to update.</param>
    /// <param name="paneLayout">The arrangement as an opaque JSON string, or null to clear it.</param>
    /// <param name="cancellationToken">Cancels the read and the write.</param>
    /// <returns>The updated stream, or null when the stream does not exist, as a concurrent delete leaves it.</returns>
    internal async ValueTask<EventStream?> UpdatePaneLayoutAsync(
        string userId,
        string eventStreamId,
        string? paneLayout,
        CancellationToken cancellationToken)
    {
        IEntityStore<EventStream> entityStore = _storeRegistry.GetEventStreamStore(userId);
        EventStream? existing = await entityStore.ReadAsync(eventStreamId, cancellationToken);

        if (existing is null)
            return null;

        EventStream updated = new(existing.Id, existing.Name, existing.InstanceRef, paneLayout);
        return await entityStore.UpdateAsync(updated, cancellationToken);
    }

    /// <summary>Lists a user's streams.</summary>
    /// <remarks>Reads every JSON file in the stream directory. At alpha scale this is acceptable; a larger entity count wants a directory-level index or a cache invalidated on write.</remarks>
    /// <param name="userId">Id of the user.</param>
    /// <param name="filter">Filter to apply, or null to list every stream.</param>
    /// <param name="cancellationToken">Cancels the list.</param>
    /// <returns>The matching streams. Empty when none match. Never null.</returns>
    internal ValueTask<IReadOnlyList<EventStream>> ListAsync(string userId, EntityStoreFilter? filter, CancellationToken cancellationToken)
    {
        return _storeRegistry.GetEventStreamStore(userId).ListAsync(filter, cancellationToken);
    }

    /// <summary>Deletes a stream's metadata entity.</summary>
    /// <remarks>The tape file remains on disk, because the audit trail is immutable.</remarks>
    /// <param name="userId">Id of the user the stream belongs to.</param>
    /// <param name="eventStreamId">Id of the stream to delete.</param>
    /// <param name="cancellationToken">Cancels the delete.</param>
    /// <returns>True when the entity was deleted; false when it did not exist.</returns>
    internal async ValueTask<bool> DeleteAsync(string userId, string eventStreamId, CancellationToken cancellationToken)
    {
        IEntityStore<EventStream> entityStore = _storeRegistry.GetEventStreamStore(userId);
        bool deleted = await entityStore.DeleteAsync(eventStreamId, cancellationToken);

        if (deleted)
            _tapeStores.TryRemove((userId, eventStreamId), out _);

        return deleted;
    }

    /// <summary>Appends an event to a stream's tape.</summary>
    /// <param name="userId">Id of the user the stream belongs to.</param>
    /// <param name="eventStreamId">Id of the stream to append to.</param>
    /// <param name="envelope">The event to append.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>The appended event, carrying the sequence number the sequencer assigned. Never null.</returns>
    internal ValueTask<EventEnvelope> AppendAsync(
        string userId,
        string eventStreamId,
        EventEnvelope envelope,
        CancellationToken cancellationToken)
    {
        FileEventStreamStore tapeStore = GetOrAddTapeStore(userId, eventStreamId);
        return tapeStore.AppendAsync(eventStreamId, envelope, cancellationToken);
    }

    /// <summary>Reads a stream's events after a sequence number.</summary>
    /// <param name="userId">Id of the user the stream belongs to.</param>
    /// <param name="eventStreamId">Id of the stream to read.</param>
    /// <param name="seq">Sequence number to read after.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The serialized events after the sequence number. Empty when none follow. Never null.</returns>
    internal ValueTask<IReadOnlyList<string>> ReadAfterAsync(
        string userId,
        string eventStreamId,
        long seq,
        CancellationToken cancellationToken)
    {
        FileEventStreamStore tapeStore = GetOrAddTapeStore(userId, eventStreamId);
        return tapeStore.ReadAfterAsync(eventStreamId, seq, cancellationToken);
    }

    /// <summary>Reads every event of a stream.</summary>
    /// <param name="userId">Id of the user the stream belongs to.</param>
    /// <param name="eventStreamId">Id of the stream to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The stream's serialized events, in append order. Empty when the stream holds none. Never null.</returns>
    internal ValueTask<IReadOnlyList<string>> ReadAllAsync(
        string userId,
        string eventStreamId,
        CancellationToken cancellationToken)
    {
        FileEventStreamStore tapeStore = GetOrAddTapeStore(userId, eventStreamId);
        return tapeStore.ReadAllAsync(eventStreamId, cancellationToken);
    }

    private FileEventStreamStore GetOrAddTapeStore(string userId, string eventStreamId)
    {
        return _tapeStores.GetOrAdd((userId, eventStreamId), key =>
        {
            string tapesRoot = _layout.EventStreamTapesRoot(key.user);
            Directory.CreateDirectory(tapesRoot);
            return new FileEventStreamStore(key.eventStreamId, tapesRoot, _sequencer);
        });
    }
}
