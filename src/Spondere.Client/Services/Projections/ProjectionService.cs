using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Events;
using Spondere.Client.Events;
using Spondere.Client.Projections;
using Spondere.Client.Services.Content;
using Spondere.Client.Services.Entities;
using Spondere.Core.Entities;
using Spondere.Core.Events;

namespace Spondere.Client.Services.Projections;

/// <summary>The UI's seam onto projection state.</summary>
/// <remarks>
/// Wraps the projection engines and exposes state and change notifications to the UI, which never reaches an
/// engine, the event bus, or the stores directly.
/// The service resolves which projections a stream runs from the archetype the stream's instance references, so
/// the browser asks for a stream's projections and never names them itself.
/// The service unifies the two paths that change state, the event bus and the content stream, by dispatching
/// every notification through the injected callback. The engines report on whatever thread they run on, and the
/// callback carries each notification onward, so every consumer sees it on one thread.
/// A stream runs one engine per projection it declares, so all state and lifecycle here is keyed by the stream
/// and the projection together.
/// Per-stream engine work is serialized by a per-stream semaphore; the engine map for a stream is created
/// atomically. State reads take the same semaphore, so a read never sees a map being cleared.
/// Each stream's entry counts the connections watching it: its engine set is created when the count rises from
/// zero and destroyed when the count returns to zero.
/// </remarks>
public sealed partial class ProjectionService
{
    private readonly EntityService _entityService;
    private readonly ProjectionDefinitionRegistry _definitionRegistry;
    private readonly EventBusRegistry _busRegistry;
    private readonly IEventStreamStore _eventStreamStore;
    private readonly StateCache _stateCache;
    private readonly ContentCacheService _contentCache;
    private readonly ILogger<ProjectionService> _logger;
    private readonly Dictionary<string, StreamEntry> _streams = [];

    /// <summary>The content streams still open in this process.</summary>
    /// <remarks>Guarded by <see cref="_streamsLock"/>. Entries are dropped once a stream finishes.</remarks>
    private readonly List<OpenStreamRegistration> _openStreams = [];

    /// <summary>Guards <see cref="_streams"/> and every entry's reference count.</summary>
    /// <remarks>
    /// Held only for lookups, insertions, removals, and integer arithmetic: no await and no I/O run under it.
    /// The engine work runs under the stream's own <see cref="StreamEntry.Gate"/> instead, so one stream's
    /// activation never blocks another stream's.
    /// </remarks>
    private readonly Lock _streamsLock = new();

    /// <summary>Raised when any projection's state changes.</summary>
    /// <remarks>
    /// Carries the stream id and the projection id, so a listener can route the change to one projection's view.
    /// The state is null for a delta change: the change carries the values, and a listener applies them to the state it holds.
    /// </remarks>
    public event Action<string, string, ProjectionState?, ProjectionChange>? StateChanged;

    internal ProjectionService(
        EntityService entityService,
        ProjectionDefinitionRegistry definitionRegistry,
        EventBusRegistry busRegistry,
        IEventStreamStore eventStreamStore,
        StateCache stateCache,
        ContentCacheService contentCache,
        ILogger<ProjectionService> logger)
    {
        _entityService = entityService;
        _definitionRegistry = definitionRegistry;
        _busRegistry = busRegistry;
        _eventStreamStore = eventStreamStore;
        _stateCache = stateCache;
        _contentCache = contentCache;
        _logger = logger;
    }

    /// <summary>Activates every projection a stream declares and counts the caller as one of its viewers.</summary>
    /// <remarks>
    /// The stream's instance names the archetype, and the archetype names the projections, so the service resolves
    /// the association itself and activates each declared projection.
    /// A stream whose instance or archetype is missing has no projections to activate, which is an expected
    /// outcome: the stream still opens, and its viewport shows the panes that need no projection.
    /// The reference is counted before the engine work, so two connections watching one stream share one engine set.
    /// Activating a projection that is already active does not replace the running engine, because the first
    /// engine's bus subscription would leak. The current state is re-emitted as a full change instead, so a
    /// resubscriber gets a snapshot.
    /// The whole activation runs under the stream's lifecycle guard, so it cannot interleave with a deactivation
    /// of the same stream. A caller must release the reference with <see cref="DeactivateAsync"/> exactly once.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream to activate.</param>
    /// <param name="cancellationToken">Cancels the resolution and the activation.</param>
    public async Task ActivateAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        StreamEntry? entry;
        lock (_streamsLock)
        {
            if (!_streams.TryGetValue(eventStreamId, out entry))
            {
                entry = new StreamEntry();
                _streams[eventStreamId] = entry;
            }

            entry.RefCount++;
        }

        await entry.Gate.WaitAsync(cancellationToken);
        try
        {
            IReadOnlyList<string> projectionIds = await ResolveProjectionIdsAsync(eventStreamId, cancellationToken);

            if (projectionIds.Count == 0)
            {
                _logger.LogInformation("Stream {EventStreamId} declares no projection", eventStreamId);
                return;
            }

            List<ProjectionEngine> createdEngines = [];

            foreach (string projectionId in projectionIds)
            {
                if (entry.Engines.TryGetValue(projectionId, out ProjectionEngine? existing))
                {
                    StateChanged?.Invoke(eventStreamId, projectionId, existing.GetSnapshot(), ProjectionChange.Full);

                    continue;
                }

                if (!_definitionRegistry.IsRegistered(projectionId))
                {
                    _logger.LogWarning(
                        "Stream {EventStreamId} declares unregistered projection {ProjectionId}",
                        eventStreamId, projectionId);
                    continue;
                }

                ProjectionDefinition definition = _definitionRegistry.Create(projectionId, eventStreamId);
                ProjectionEngine engine = new(
                    definition, eventStreamId, _eventStreamStore, _busRegistry, _stateCache, _contentCache, _logger);

                engine.StateChanged += (state, change) =>
                    StateChanged?.Invoke(eventStreamId, projectionId, state, change);

                entry.Engines[projectionId] = engine;
                createdEngines.Add(engine);

                _logger.LogInformation(
                    "Activating projection {ProjectionId} for stream {EventStreamId}",
                    projectionId, eventStreamId);
                await engine.ActivateAsync(cancellationToken);
            }

            ReconnectOpenStreams(eventStreamId, createdEngines);
        }
        finally
        {
            entry.Gate.Release();
        }
    }

    /// <summary>Releases one viewer of a stream, and deactivates its projections when no viewer is left.</summary>
    /// <remarks>
    /// Does nothing when the stream has no entry, and does nothing to the engines when another viewer still holds
    /// a reference. The reference is released under the stream's lifecycle guard, together with the teardown, so no
    /// activation can complete between the count reaching zero and the engines being destroyed. The entry is
    /// removed after the guard is released, when the reference count is still zero.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream to deactivate.</param>
    /// <param name="cancellationToken">Cancels the wait for the stream's lifecycle guard and the teardown.</param>
    public async Task DeactivateAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        StreamEntry? entry;
        lock (_streamsLock)
        {
            if (!_streams.TryGetValue(eventStreamId, out entry))
                return;
        }

        await entry.Gate.WaitAsync(cancellationToken);
        try
        {
            // Released under the guard: the count and the teardown are one step, so an activation cannot complete
            // between the count reaching zero and the engines being cleared.
            lock (_streamsLock)
            {
                if (--entry.RefCount > 0)
                    return;
            }

            foreach (KeyValuePair<string, ProjectionEngine> engineEntry in entry.Engines)
            {
                _logger.LogInformation(
                    "Deactivating projection {ProjectionId} for stream {EventStreamId}",
                    engineEntry.Key, eventStreamId);
                await engineEntry.Value.DeactivateAsync(cancellationToken);
            }

            entry.Engines.Clear();
        }
        finally
        {
            entry.Gate.Release();
        }

        // Re-checked after the guard is released: a viewer that arrived while the engines were being destroyed
        // counted itself against this entry, and its activation expects to find it here.
        lock (_streamsLock)
        {
            if (entry.RefCount == 0)
                _streams.Remove(eventStreamId);
        }
    }

    /// <summary>Gets the current state of every active projection on a stream.</summary>
    /// <remarks>Takes the stream's lifecycle guard, so it never reads an engine map that is being cleared.</remarks>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <param name="cancellationToken">Cancels the wait for the stream's lifecycle guard.</param>
    /// <returns>The state per projection id. Empty when the stream has no active projection. Never null.</returns>
    public async Task<IReadOnlyDictionary<string, ProjectionState>> GetStatesAsync(
        string eventStreamId,
        CancellationToken cancellationToken)
    {
        Dictionary<string, ProjectionState> statesByProjectionId = [];

        StreamEntry? entry;
        lock (_streamsLock)
        {
            if (!_streams.TryGetValue(eventStreamId, out entry))
                return statesByProjectionId;
        }

        await entry.Gate.WaitAsync(cancellationToken);
        try
        {
            foreach (KeyValuePair<string, ProjectionEngine> engineEntry in entry.Engines)
                statesByProjectionId[engineEntry.Key] = engineEntry.Value.GetSnapshot();
        }
        finally
        {
            entry.Gate.Release();
        }

        return statesByProjectionId;
    }

    /// <summary>Routes a newly created content stream to every active projection on the stream.</summary>
    /// <remarks>
    /// Every projection on the stream sees the stream, because any of them may bind its channels. A projection
    /// that binds none ignores it.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream the run belongs to.</param>
    /// <param name="contentStream">The stream that was created.</param>
    /// <param name="loopContext">The loop iterations the stream's node runs in, or null outside a loop.</param>
    public void OnContentStreamCreated(string eventStreamId, IContentStream contentStream, IReadOnlyList<LoopContextEntry>? loopContext)
    {
        StreamEntry? entry;
        lock (_streamsLock)
        {
            PruneClosedStreams();
            _openStreams.Add(new OpenStreamRegistration(eventStreamId, contentStream, loopContext));

            if (!_streams.TryGetValue(eventStreamId, out entry))
                return;
        }

        foreach (ProjectionEngine engine in entry.Engines.Values)
            engine.OnContentStreamCreated(contentStream, loopContext);
    }

    /// <summary>Re-binds freshly created engines to the streams still open for the event stream.</summary>
    /// <remarks>
    /// Streams that finished since registration are pruned and never re-bound.
    /// Engines that stayed alive keep their bindings and are not re-bound.
    /// </remarks>
    private void ReconnectOpenStreams(string eventStreamId, List<ProjectionEngine> engines)
    {
        if (engines.Count == 0)
            return;

        List<OpenStreamRegistration> open;
        lock (_streamsLock)
        {
            PruneClosedStreams();
            open = _openStreams.Where(registration => registration.EventStreamId == eventStreamId).ToList();
        }

        foreach (ProjectionEngine engine in engines)
            foreach (OpenStreamRegistration registration in open)
                engine.OnContentStreamCreated(registration.Stream, registration.LoopContext);
    }

    /// <summary>Drops the registrations whose stream has closed. Caller holds <see cref="_streamsLock"/>.</summary>
    private void PruneClosedStreams() => _openStreams.RemoveAll(registration => registration.Stream.IsClosed);

    /// <summary>Resolves the archetype a stream runs.</summary>
    /// <remarks>
    /// The association lives on the archetype, so it resolves stream to instance to archetype. A missing stream,
    /// instance, or archetype yields null: the association cannot be read.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The stream's archetype, or null when the stream, its instance reference, or its archetype is missing.</returns>
    private async Task<Archetype?> ResolveArchetypeAsync(
        string eventStreamId,
        CancellationToken cancellationToken)
    {
        EventStream? stream = await _entityService.GetEventStreamAsync(eventStreamId, cancellationToken);
        if (stream?.InstanceRef is null)
            return null;

        Instance? instance = await _entityService.GetInstanceAsync(stream.InstanceRef, cancellationToken);
        if (instance is null)
            return null;

        return await _entityService.GetArchetypeAsync(instance.ArchetypeRef, cancellationToken);
    }

    /// <summary>Resolves the projections a stream declares.</summary>
    /// <remarks>
    /// A stream whose archetype cannot be read declares no projections: the stream opens with the panes that need
    /// none.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The declared projection ids, in declared order. Empty when the stream declares none. Never null.</returns>
    private async Task<IReadOnlyList<string>> ResolveProjectionIdsAsync(
        string eventStreamId,
        CancellationToken cancellationToken)
        => (await ResolveArchetypeAsync(eventStreamId, cancellationToken))?.Projections ?? [];

    /// <summary>An open content stream that newly activated engines can re-bind to.</summary>
    /// <param name="EventStreamId">Id of the stream the content stream belongs to.</param>
    /// <param name="Stream">The open content stream.</param>
    /// <param name="LoopContext">The loop iterations the stream's node runs in, or null outside a loop.</param>
    private sealed record OpenStreamRegistration(string EventStreamId, IContentStream Stream, IReadOnlyList<LoopContextEntry>? LoopContext);

    /// <summary>Per-stream lifecycle state: the engine map, the viewers watching it, and the guard around the engine work.</summary>
    private sealed class StreamEntry
    {
        /// <summary>The stream's engines, keyed by projection id. Mutated only under <see cref="Gate"/>.</summary>
        internal Dictionary<string, ProjectionEngine> Engines { get; } = [];

        /// <summary>Serializes the engine work of activate, deactivate, and state reading for the stream.</summary>
        /// <remarks>
        /// Held across the engine's I/O. One gate belongs to one stream, so streams do not block one another.
        /// </remarks>
        internal SemaphoreSlim Gate { get; } = new(1, 1);

        /// <summary>The number of connections watching the stream.</summary>
        /// <remarks>Read and written only under the service's stream lock. The engine set exists while it is above zero.</remarks>
        internal int RefCount { get; set; }
    }
}
