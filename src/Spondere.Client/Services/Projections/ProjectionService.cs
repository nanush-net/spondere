using System.Collections.Concurrent;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Events;
using Spondere.Client.Events;
using Spondere.Client.Projections;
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
/// Per-stream activation and deactivation are serialized by a per-stream semaphore; the engine map for a stream
/// is created atomically. State reads do not take the semaphore.
/// </remarks>
public sealed class ProjectionService
{
    private readonly EntityService _entityService;
    private readonly ProjectionDefinitionRegistry _definitionRegistry;
    private readonly EventBusRegistry _busRegistry;
    private readonly IEventStreamStore _eventStreamStore;
    private readonly StateCache _stateCache;
    private readonly ContentCache _contentCache;
    private readonly ILogger<ProjectionService> _logger;
    private readonly ConcurrentDictionary<string, StreamEntry> _streams = new();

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
        ContentCache contentCache,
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

    /// <summary>Activates every projection a stream declares.</summary>
    /// <remarks>
    /// The stream's instance names the archetype, and the archetype names the projections, so the service resolves
    /// the association itself and activates each declared projection.
    /// A stream whose instance or archetype is missing has no projections to activate, which is an expected
    /// outcome: the stream still opens, and its viewport shows the panes that need no projection.
    /// Activating a projection that is already active does not replace the running engine, because the first
    /// engine's bus subscription would leak. The current state is re-emitted as a full change instead, so a
    /// resubscriber gets a snapshot.
    /// The whole activation runs under the stream's lifecycle guard, so it cannot interleave with a deactivation
    /// of the same stream.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream to activate.</param>
    /// <param name="cancellationToken">Cancels the resolution and the activation.</param>
    public async Task ActivateAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        StreamEntry entry = GetOrCreateEntry(eventStreamId);
        await entry.Gate.WaitAsync(cancellationToken);
        try
        {
            IReadOnlyList<string> projectionIds = await ResolveProjectionIdsAsync(eventStreamId, cancellationToken);

            if (projectionIds.Count == 0)
            {
                _logger.LogInformation("Stream {EventStreamId} declares no projection", eventStreamId);
                return;
            }

            foreach (string projectionId in projectionIds)
            {
                if (entry.Engines.TryGetValue(projectionId, out ProjectionEngine? existing))
                {
                    //_logger.LogWarning(
                    //    "Projection {ProjectionId} for stream {EventStreamId} is already active, re-emitting state",
                    //    projectionId, eventStreamId);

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
                    definition, eventStreamId, _eventStreamStore, _busRegistry, _stateCache, _contentCache);

                engine.StateChanged += (state, change) =>
                    StateChanged?.Invoke(eventStreamId, projectionId, state, change);

                entry.Engines[projectionId] = engine;

                _logger.LogInformation(
                    "Activating projection {ProjectionId} for stream {EventStreamId}",
                    projectionId, eventStreamId);
                await engine.ActivateAsync(cancellationToken);
            }
        }
        finally
        {
            entry.Gate.Release();
        }
    }

    /// <summary>Deactivates every projection of a stream.</summary>
    /// <remarks>Does nothing when the stream has no active projection. Runs under the stream's lifecycle guard.</remarks>
    /// <param name="eventStreamId">Id of the stream to deactivate.</param>
    /// <param name="cancellationToken">Cancels the deactivation.</param>
    public async Task DeactivateAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        StreamEntry entry = GetOrCreateEntry(eventStreamId);

        await entry.Gate.WaitAsync(cancellationToken);
        try
        {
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
    }

    /// <summary>Gets the current state of every active projection on a stream.</summary>
    /// <remarks>Reads the stream's engine map directly; an engine mid-activation reports its current state, and its completion publishes the full change.</remarks>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <returns>The state per projection id. Empty when the stream has no active projection. Never null.</returns>
    public IReadOnlyDictionary<string, ProjectionState> GetStates(string eventStreamId)
    {
        Dictionary<string, ProjectionState> statesByProjectionId = [];

        if (!_streams.TryGetValue(eventStreamId, out StreamEntry? entry))
            return statesByProjectionId;

        foreach (KeyValuePair<string, ProjectionEngine> engineEntry in entry.Engines)
            statesByProjectionId[engineEntry.Key] = engineEntry.Value.GetSnapshot();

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
        if (!_streams.TryGetValue(eventStreamId, out StreamEntry? entry))
            return;

        foreach (ProjectionEngine engine in entry.Engines.Values)
            engine.OnContentStreamCreated(contentStream, loopContext);
    }

    /// <summary>Resolves a content reference to its text.</summary>
    /// <remarks>The projection engines pin the content an active projection references, so this is usually a cache hit.</remarks>
    /// <param name="contentRef">Reference to resolve.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The content decoded as UTF-8 text, or null when the reference is empty.</returns>
    /// <exception cref="InvalidOperationException">The reference resolves to nothing, which means a dangling content reference.</exception>
    public async Task<string?> ResolveContentAsync(string contentRef, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(contentRef))
            return null;

        ReadOnlyMemory<byte> bytes = await _contentCache.GetAsync(contentRef, cancellationToken);
        return System.Text.Encoding.UTF8.GetString(bytes.ToArray());
    }

    /// <summary>Resolves the projections a stream declares.</summary>
    /// <remarks>
    /// The association lives on the archetype, so it resolves stream to instance to archetype. A missing stream,
    /// instance, or archetype yields no projections: the association cannot be read, and the stream opens with the
    /// panes that need none.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The declared projection ids, in declared order. Empty when the stream declares none. Never null.</returns>
    private async Task<IReadOnlyList<string>> ResolveProjectionIdsAsync(
        string eventStreamId,
        CancellationToken cancellationToken)
    {
        EventStream? stream = await _entityService.GetEventStreamAsync(eventStreamId, cancellationToken);
        if (stream?.InstanceRef is null)
            return [];

        Instance? instance = await _entityService.GetInstanceAsync(stream.InstanceRef, cancellationToken);
        if (instance is null)
            return [];

        Archetype? archetype = await _entityService.GetArchetypeAsync(instance.ArchetypeRef, cancellationToken);
        return archetype?.Projections ?? [];
    }

    /// <summary>Gets the stream's lifecycle entry, creating it when the stream has none.</summary>
    /// <remarks>Concurrent first callers receive the same entry; the factory has no side effects beyond construction.</remarks>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <returns>The stream's entry. Never null.</returns>
    private StreamEntry GetOrCreateEntry(string eventStreamId) =>
        _streams.GetOrAdd(eventStreamId, _ => new StreamEntry());

    /// <summary>Per-stream lifecycle state: the engine map and the guard that serializes activate against deactivate.</summary>
    private sealed class StreamEntry
    {
        /// <summary>The stream's engines, keyed by projection id. Mutated only under <see cref="Gate"/>.</summary>
        internal Dictionary<string, ProjectionEngine> Engines { get; } = [];

        /// <summary>Serializes activate and deactivate for the stream.</summary>
        internal SemaphoreSlim Gate { get; } = new(1, 1);
    }
}
