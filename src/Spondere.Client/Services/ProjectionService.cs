using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Client.Events;
using Spondere.Client.Projections;
using Spondere.Core.Events;

namespace Spondere.Client.Services;

/// <summary>The UI's seam onto projection state.</summary>
/// <remarks>
/// Wraps the projection engine and exposes state and change notifications to the UI, which never reaches the
/// engine, the event bus, or the stores directly.
/// The service unifies the two paths that change state, the event bus and the content stream, by dispatching
/// every notification through the injected callback. The engine reports on whatever thread it runs on, and the
/// callback carries each notification onward, so every consumer sees it on one thread.
/// </remarks>
public sealed class ProjectionService
{
    private readonly EventBusRegistry _busRegistry;
    private readonly IEventStreamStore _eventStreamStore;
    private readonly StateCache _stateCache;
    private readonly ContentCache _contentCache;
    private readonly Action<Action> _dispatch;
    private readonly ILogger<ProjectionService> _logger;
    private readonly Dictionary<string, ProjectionEngine> _engines = [];

    /// <summary>Raised when any projection's state changes.</summary>
    /// <remarks>Carries the stream id, so a listener can filter; several projections can run at once.</remarks>
    public event Action<string, ProjectionState, ProjectionChange>? StateChanged;

    internal ProjectionService(
        EventBusRegistry busRegistry,
        IEventStreamStore eventStreamStore,
        StateCache stateCache,
        ContentCache contentCache,
        Action<Action> dispatch,
        ILogger<ProjectionService> logger)
    {
        _busRegistry = busRegistry;
        _eventStreamStore = eventStreamStore;
        _stateCache = stateCache;
        _contentCache = contentCache;
        _dispatch = dispatch;
        _logger = logger;
    }

    /// <summary>Activates a stream's projection.</summary>
    /// <remarks>
    /// Builds the engine, wires its state change to the dispatch callback, and activates it, which loads the
    /// cache, catches up, and subscribes to the bus.
    /// Activating a stream whose projection is already active does not replace the running engine, because the
    /// first engine's bus subscription would leak. The current state is re-emitted as a full change instead, so
    /// a resubscriber gets a snapshot.
    /// The chat projection is always the definition used; a second projection type adds a parameter.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream to activate.</param>
    /// <param name="cancellationToken">Cancels the activation.</param>
    public async Task ActivateAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        if (_engines.TryGetValue(eventStreamId, out ProjectionEngine? existing))
        {
            _logger.LogWarning(
                "Projection for stream {EventStreamId} is already active, re-emitting state",
                eventStreamId);
            _dispatch(() => StateChanged?.Invoke(eventStreamId, existing.CurrentState, ProjectionChange.Full));
            return;
        }

        ProjectionDefinition definition = ChatProjectionDefinition.Create(eventStreamId);
        ProjectionEngine engine = new(definition, _eventStreamStore, _busRegistry, _stateCache, _contentCache);

        engine.StateChanged += (state, change) =>
            _dispatch(() => StateChanged?.Invoke(eventStreamId, state, change));

        _engines[eventStreamId] = engine;

        _logger.LogInformation("Activating projection for stream {EventStreamId}", eventStreamId);
        await engine.ActivateAsync(cancellationToken);
    }

    /// <summary>Deactivates a stream's projection.</summary>
    /// <remarks>Does nothing when the stream has no active projection.</remarks>
    /// <param name="eventStreamId">Id of the stream to deactivate.</param>
    /// <param name="cancellationToken">Cancels the deactivation.</param>
    public async Task DeactivateAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        if (!_engines.TryGetValue(eventStreamId, out ProjectionEngine? engine))
            return;

        _logger.LogInformation("Deactivating projection for stream {EventStreamId}", eventStreamId);
        await engine.DeactivateAsync(cancellationToken);
        _engines.Remove(eventStreamId);
    }

    /// <summary>Gets a stream's current projection state.</summary>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <returns>The state, or null when the stream has no active projection.</returns>
    public ProjectionState? GetState(string eventStreamId)
        => _engines.TryGetValue(eventStreamId, out ProjectionEngine? engine) ? engine.CurrentState : null;

    /// <summary>Routes a newly created content stream to the stream's projection.</summary>
    /// <remarks>Does nothing when the stream has no active projection.</remarks>
    /// <param name="eventStreamId">Id of the stream the run belongs to.</param>
    /// <param name="contentStream">The stream that was created.</param>
    public void OnContentStreamCreated(string eventStreamId, IContentStream contentStream)
    {
        if (_engines.TryGetValue(eventStreamId, out ProjectionEngine? engine))
            engine.OnContentStreamCreated(contentStream);
    }

    /// <summary>Resolves a content reference to its text.</summary>
    /// <remarks>The projection engine pins the content an active projection references, so this is usually a cache hit.</remarks>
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
}
