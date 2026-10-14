using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Spondere.Core;
using Spondere.Abstractions.Events;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

// Server-side owner of EventStream lifecycle. One compound creation act:
// mint id, persist EventStream metadata entity, create FileEventStreamStore,
// write StreamCreated as the tape's first event. Caches per (user, eventStreamId).
//
// The tape is a consequence of the object existing, not a second birth.
// StreamCreated is written at creation time, not lazily on first append.
//
// Best-effort atomicity: entity is persisted first (the birth record). If
// tape initialization fails, the entity is deleted and the error propagates.
internal sealed class EventStreamService
{
    private readonly string _root;
    private readonly EventSequencer _sequencer;
    private readonly StoreRegistry _storeRegistry;
    private readonly ILogger<EventStreamService> _logger;
    private readonly ConcurrentDictionary<(string user, string eventStreamId), FileEventStreamStore> _tapeStores = new();

    internal EventStreamService(
        string root,
        EventSequencer sequencer,
        StoreRegistry storeRegistry,
        ILogger<EventStreamService> logger)
    {
        _root = root;
        _sequencer = sequencer;
        _storeRegistry = storeRegistry;
        _logger = logger;
    }

    // Compound creation: entity + tape + StreamCreated. One id, one birth.
    internal async ValueTask<EventStream> CreateAsync(
        string userId,
        string name,
        string? instanceRef,
        CancellationToken cancellationToken)
    {
        string eventStreamId = Guid.NewGuid().ToString("N");
        EventStream eventStream = new(eventStreamId, name, instanceRef);

        // Persist the metadata entity first - it is the birth record.
        IEntityStore<EventStream> entityStore = _storeRegistry.GetEventStreamStore(userId);
        await entityStore.CreateAsync(eventStream, cancellationToken);

        // Create and initialize the tape. If this fails, delete the entity
        // and propagate the error (best-effort cleanup).
        try
        {
            string userRoot = Path.Combine(_root, userId);
            Directory.CreateDirectory(userRoot);

            FileEventStreamStore tapeStore = new(eventStreamId, userRoot, _sequencer);
            await tapeStore.InitializeAsync(cancellationToken);

            _tapeStores[(userId, eventStreamId)] = tapeStore;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Failed to initialize event stream tape for {EventStreamId} (user {UserId}). Cleaning up entity.",
                eventStreamId,
                userId);

            await entityStore.DeleteAsync(eventStreamId, cancellationToken);
            throw;
        }

        return eventStream;
    }

    internal ValueTask<EventStream?> ReadAsync(string userId, string eventStreamId, CancellationToken cancellationToken)
    {
        return _storeRegistry.GetEventStreamStore(userId).ReadAsync(eventStreamId, cancellationToken);
    }

    // Rename: read-modify-write of the metadata entity, preserving instanceRef.
    // Null when the stream does not exist (expected - a concurrent delete).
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

        EventStream renamed = new(existing.Id, name, existing.InstanceRef);
        return await entityStore.UpdateAsync(renamed, cancellationToken);
    }

    // Note: ListAsync deserializes every JSON file in the entity directory.
    // Fine for alpha scale. When entity counts grow, consider a directory-level
    // index or caching with invalidation on create/update/delete.
    internal ValueTask<IReadOnlyList<EventStream>> ListAsync(string userId, StoreFilter? filter, CancellationToken cancellationToken)
    {
        return _storeRegistry.GetEventStreamStore(userId).ListAsync(filter, cancellationToken);
    }

    internal async ValueTask<bool> DeleteAsync(string userId, string eventStreamId, CancellationToken cancellationToken)
    {
        IEntityStore<EventStream> entityStore = _storeRegistry.GetEventStreamStore(userId);
        bool deleted = await entityStore.DeleteAsync(eventStreamId, cancellationToken);

        if (deleted)
            _tapeStores.TryRemove((userId, eventStreamId), out _);

        return deleted;
    }

    internal ValueTask<EventEnvelope> AppendAsync(
        string userId,
        string eventStreamId,
        EventEnvelope envelope,
        CancellationToken cancellationToken)
    {
        FileEventStreamStore tapeStore = GetOrAddTapeStore(userId, eventStreamId);
        return tapeStore.AppendAsync(eventStreamId, envelope, cancellationToken);
    }

    internal ValueTask<IReadOnlyList<string>> ReadAfterAsync(
        string userId,
        string eventStreamId,
        long seq,
        CancellationToken cancellationToken)
    {
        FileEventStreamStore tapeStore = GetOrAddTapeStore(userId, eventStreamId);
        return tapeStore.ReadAfterAsync(eventStreamId, seq, cancellationToken);
    }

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
            string userRoot = Path.Combine(_root, key.user);
            Directory.CreateDirectory(userRoot);
            return new FileEventStreamStore(key.eventStreamId, userRoot, _sequencer);
        });
    }
}