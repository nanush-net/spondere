using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Client.Events;
using Spondere.Client.Projections;
using Spondere.Core.Events;

namespace Spondere.Client.Services;

// The public seam onto projection state. Wraps the internal ProjectionEngine
// and exposes state + change notifications to the UI. The UI never touches the
// engine, the event bus, or the stores directly. (D-ES-017, D-UI-041)
//
// The service is the unification point for the two state-change paths (event
// bus + content stream): the engine fires on whatever thread it runs on, the
// service dispatches every notification to the UI thread via the injected
// _dispatch callback. One dispatch point, every consumer on the UI thread.
//
// Public so the UI can consume it; the constructor is internal because only
// Spondere.Client can build the server-backed engine and stores. Registration
// happens through AddProjectionService (which also injects the UI dispatch).
public sealed class ProjectionService
{
    private readonly EventBusRegistry _busRegistry;
    private readonly IEventStreamStore _eventStreamStore;
    private readonly StateCache _stateCache;
    private readonly ContentCache _contentCache;
    private readonly Action<Action> _dispatch;
    private readonly ILogger<ProjectionService> _logger;
    private readonly Dictionary<string, ProjectionEngine> _engines = [];

    // Fires when any projection's state changes. streamId lets listeners
    // filter - multiple projections can run simultaneously (future).
    public event Action<string, ProjectionState, ProjectionChange>? StateChanged;

    // dispatch: injected from the host composition root. In the web UI this is
    // the SignalR hub push (D-UI-045); Spondere.Client holds no UI framework
    // reference - the callback bridges the gap without pulling UI dependencies
    // into the client library.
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

    // Activate a chat projection for this stream. Creates the engine, wires
    // StateChanged, activates (load cache, catch up, subscribe to bus).
    // Alpha: always creates a ChatProjectionDefinition. When a second
    // projection type arrives, add a projectionName parameter (YAGNI).
    public async Task ActivateAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        if (_engines.TryGetValue(eventStreamId, out ProjectionEngine? existing))
        {
            // Already active: a second activation would orphan the first engine
            // (its bus subscription never disposed). Refuse rather than overwrite.
            // Re-emit the current state as a full change so the (re)subscriber
            // gets an initial snapshot - on refresh the engine is already active
            // and the engine's own activate push will not fire again.
            _logger.LogWarning(
                "Projection for stream {EventStreamId} is already active, re-emitting state",
                eventStreamId);
            _dispatch(() => StateChanged?.Invoke(eventStreamId, existing.CurrentState, ProjectionChange.Full));
            return;
        }

        // ChatProjectionDefinition will be removed once we move to fully user defined projections
        ProjectionDefinition definition = ChatProjectionDefinition.Create(eventStreamId);
        ProjectionEngine engine = new(definition, _eventStreamStore, _busRegistry, _stateCache, _contentCache);

        engine.StateChanged += (state, change) =>
            _dispatch(() => StateChanged?.Invoke(eventStreamId, state, change));

        _engines[eventStreamId] = engine;

        _logger.LogInformation("Activating projection for stream {EventStreamId}", eventStreamId);
        await engine.ActivateAsync(cancellationToken);
    }

    public async Task DeactivateAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        if (!_engines.TryGetValue(eventStreamId, out ProjectionEngine? engine))
            return;

        _logger.LogInformation("Deactivating projection for stream {EventStreamId}", eventStreamId);
        await engine.DeactivateAsync(cancellationToken);
        _engines.Remove(eventStreamId);
    }

    public ProjectionState? GetState(string eventStreamId)
        => _engines.TryGetValue(eventStreamId, out ProjectionEngine? engine) ? engine.CurrentState : null;

    // Called by the run flow (step 6) when GraphRuntime creates a content stream.
    // The service routes it to the engine, which delegates to StreamBinder.
    public void OnContentStreamCreated(string eventStreamId, IContentStream contentStream)
    {
        if (_engines.TryGetValue(eventStreamId, out ProjectionEngine? engine))
            engine.OnContentStreamCreated(contentStream);
    }

    // Resolve a content_ref to displayable text via ContentCache. The service
    // owns the content cache; the VM calls this to resolve final message
    // content (content_ref set by InferenceCompleted). Content is pinned by
    // the projection engine while active, so this is usually a cache hit.
    public async Task<string?> ResolveContentAsync(string contentRef, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(contentRef))
            return null;

        ReadOnlyMemory<byte> bytes = await _contentCache.GetAsync(contentRef, cancellationToken);
        return System.Text.Encoding.UTF8.GetString(bytes.ToArray());
    }
}
