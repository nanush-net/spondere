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
    /// <param name="instanceRef">Id of the instance the stream relates to. The caller holds it from the instance it is creating the stream for.</param>
    /// <param name="projectRef">Id of the project the stream belongs to. The caller holds it from the project it is creating the stream in.</param>
    /// <param name="cancellationToken">Cancels the creation.</param>
    /// <returns>The created stream. Never null.</returns>
    /// <exception cref="IOException">The tape could not be initialized. The metadata entity is deleted before the error propagates.</exception>
    /// <exception cref="UnauthorizedAccessException">The tape directory or file cannot be written. The metadata entity is deleted before the error propagates.</exception>
    internal async ValueTask<EventStream> CreateAsync(
        string userId,
        string name,
        string instanceRef,
        string projectRef,
        CancellationToken cancellationToken)
    {
        string eventStreamId = EntityIds.NewId();
        EventStream eventStream = new(eventStreamId, name, instanceRef, projectRef, null, DateTimeOffset.UtcNow, folder: null);

        IEntityStore<EventStream> entityStore = _storeRegistry.GetEventStreamStore(userId);
        await entityStore.CreateAsync(eventStream, cancellationToken);

        try
        {
            FileEventStreamStore tapeStore = GetOrAddTapeStore(userId, eventStreamId);
            await tapeStore.InitializeAsync(eventStreamId, instanceRef, projectRef, cancellationToken);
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

        EventStream renamed = new(
            existing.Id, name, existing.InstanceRef, existing.ProjectRef,
            existing.PaneLayout, existing.LastEventDateTime, existing.Folder, existing.Unread);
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

        EventStream updated = new(
            existing.Id, existing.Name, existing.InstanceRef, existing.ProjectRef,
            paneLayout, existing.LastEventDateTime, existing.Folder, existing.Unread);

        return await entityStore.UpdateAsync(updated, cancellationToken);
    }

    /// <summary>Sets a stream's folder, or clears it.</summary>
    /// <remarks>
    /// Reads the metadata entity, replaces its folder, and writes it back, preserving every other field.
    /// A non-null folder must name an entry in the owning instance's registry, or the call reports the name as unknown.
    /// </remarks>
    /// <param name="userId">Id of the user the stream belongs to.</param>
    /// <param name="eventStreamId">Id of the stream to update.</param>
    /// <param name="folder">The folder to file the stream under, or null to clear it.</param>
    /// <param name="cancellationToken">Cancels the read and the write.</param>
    /// <returns>The outcome of the call.</returns>
    internal async ValueTask<SetFolderResult> SetFolderAsync(
        string userId,
        string eventStreamId,
        string? folder,
        CancellationToken cancellationToken)
    {
        IEntityStore<EventStream> entityStore = _storeRegistry.GetEventStreamStore(userId);
        EventStream? existing = await entityStore.ReadAsync(eventStreamId, cancellationToken);

        if (existing is null)
            return new SetFolderResult(SetFolderOutcome.StreamNotFound, null);

        string? folderToStore = null;
        if (folder is not null)
        {
            IEntityStore<Instance> instanceStore = _storeRegistry.GetInstanceStore(userId);
            Instance? instance = await instanceStore.ReadAsync(existing.InstanceRef, cancellationToken);

            // The registry's casing wins, so a stream filed as "research" matches the "Research" folder everywhere.
            folderToStore = instance?.StreamFolders.FirstOrDefault(
                entry => string.Equals(entry, folder, StringComparison.OrdinalIgnoreCase));

            if (folderToStore is null)
                return new SetFolderResult(SetFolderOutcome.UnknownFolder, null);
        }

        EventStream updated = new(
            existing.Id, existing.Name, existing.InstanceRef, existing.ProjectRef,
            existing.PaneLayout, existing.LastEventDateTime, folderToStore, existing.Unread);

        return new SetFolderResult(SetFolderOutcome.Updated, await entityStore.UpdateAsync(updated, cancellationToken));
    }

    /// <summary>Sets a stream's unread flag.</summary>
    /// <remarks>Reads the metadata entity, replaces the flag, and writes it back, preserving every other field. A no-op write is skipped when the flag already holds the requested value.</remarks>
    /// <param name="userId">Id of the user the stream belongs to.</param>
    /// <param name="eventStreamId">Id of the stream to update.</param>
    /// <param name="unread">The flag to set.</param>
    /// <param name="cancellationToken">Cancels the read and the write.</param>
    /// <returns>The updated stream, or null when it does not exist, as a concurrent delete leaves it.</returns>
    internal async ValueTask<EventStream?> SetUnreadAsync(
        string userId,
        string eventStreamId,
        bool unread,
        CancellationToken cancellationToken)
    {
        IEntityStore<EventStream> entityStore = _storeRegistry.GetEventStreamStore(userId);
        EventStream? existing = await entityStore.ReadAsync(eventStreamId, cancellationToken);

        if (existing is null)
            return null;

        if (existing.Unread == unread)
            return existing;

        EventStream updated = new(
            existing.Id, existing.Name, existing.InstanceRef, existing.ProjectRef,
            existing.PaneLayout, existing.LastEventDateTime, existing.Folder, unread);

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

    /// <summary>Archives a stream's metadata entity and its tape.</summary>
    /// <remarks>
    /// Both the entity and the tape move to the archive mirror, so nothing is removed. The tape store is dropped
    /// from the cache first, because a cached store would keep appending to a file that no longer sits at the live
    /// path. A stream with no tape still archives: the entity is what carries the record.
    /// </remarks>
    /// <param name="userId">Id of the user the stream belongs to.</param>
    /// <param name="eventStreamId">Id of the stream to archive.</param>
    /// <param name="cancellationToken">Cancels the moves.</param>
    /// <returns>True when the entity was archived; false when it did not exist.</returns>
    internal async ValueTask<bool> ArchiveAsync(string userId, string eventStreamId, CancellationToken cancellationToken)
    {
        IEntityStore<EventStream> entityStore = _storeRegistry.GetEventStreamStore(userId);

        if (await entityStore.ReadAsync(eventStreamId, cancellationToken) is null)
            return false;

        // A cached tape store would keep appending to a file that no longer sits at the live path, so it is
        // dropped before the move rather than after it.
        _tapeStores.TryRemove((userId, eventStreamId), out _);

        // A repeat archive finds the tape already moved, and a stream whose tape never landed has none to move.
        // Either way the entity is what carries the record, so its move is what the result reports.
        string tapePath = Path.Combine(_layout.EventStreamTapesRoot(userId), $"{eventStreamId}.jsonl");

        if (File.Exists(tapePath))
        {
            await FileMover.MoveAsync(
                tapePath,
                Path.Combine(_layout.ArchiveEventStreamTapesRoot(userId), $"{eventStreamId}.jsonl"),
                cancellationToken);
        }

        return await entityStore.DeleteAsync(eventStreamId, cancellationToken);
    }

    /// <summary>Appends an event to a stream's tape and records the stream's last event time.</summary>
    /// <param name="userId">Id of the user the stream belongs to.</param>
    /// <param name="eventStreamId">Id of the stream to append to.</param>
    /// <param name="envelope">The event to append.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>The appended event, carrying the sequence number the sequencer assigned. Never null.</returns>
    internal async ValueTask<EventEnvelope> AppendAsync(
        string userId,
        string eventStreamId,
        EventEnvelope envelope,
        CancellationToken cancellationToken)
    {
        FileEventStreamStore tapeStore = GetOrAddTapeStore(userId, eventStreamId);
        EventEnvelope persisted = await tapeStore.AppendAsync(eventStreamId, envelope, cancellationToken);

        IEntityStore<EventStream> entityStore = _storeRegistry.GetEventStreamStore(userId);
        EventStream? existing = await entityStore.ReadAsync(eventStreamId, cancellationToken);

        if (existing is not null)
        {
            EventStream updated = new(
                existing.Id, existing.Name, existing.InstanceRef, existing.ProjectRef, existing.PaneLayout,
                persisted.Timestamp, existing.Folder, existing.Unread);

            await entityStore.UpdateAsync(updated, cancellationToken);
        }

        return persisted;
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

    /// <summary>Reads the last event of a stream.</summary>
    /// <param name="userId">Id of the user the stream belongs to.</param>
    /// <param name="eventStreamId">Id of the stream to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The last serialized event line, or null when the tape is empty or does not exist.</returns>
    internal ValueTask<string?> ReadLastAsync(
        string userId,
        string eventStreamId,
        CancellationToken cancellationToken)
    {
        FileEventStreamStore tapeStore = GetOrAddTapeStore(userId, eventStreamId);
        return tapeStore.ReadLastAsync(eventStreamId, cancellationToken);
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

/// <summary>The outcome of setting a stream's folder.</summary>
internal enum SetFolderOutcome
{
    /// <summary>The stream was found and its folder was written.</summary>
    Updated,

    /// <summary>No stream carries the requested id.</summary>
    StreamNotFound,

    /// <summary>The folder names nothing in the owning instance's registry.</summary>
    UnknownFolder,
}

/// <summary>The result of setting a stream's folder.</summary>
/// <param name="Outcome">Which of the three set-folder outcomes occurred.</param>
/// <param name="Stream">The updated stream. Null unless <see cref="Outcome"/> is <see cref="SetFolderOutcome.Updated"/>.</param>
internal sealed record SetFolderResult(SetFolderOutcome Outcome, EventStream? Stream);
