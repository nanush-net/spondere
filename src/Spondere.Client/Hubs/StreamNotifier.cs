using Microsoft.AspNetCore.SignalR;
using Spondere.Client.Projections;
using Spondere.Client.Services;

namespace Spondere.Client.Hubs;

// Singleton bridge: subscribes to ProjectionService.StateChanged once,
// routes to the SignalR group for the stream. Keeps ProjectionService
// free of SignalR dependencies. IHubContext<StreamHub> is thread-safe -
// safe to call from any thread, no dispatch marshalling needed.
internal sealed class StreamNotifier
{
    private readonly IHubContext<StreamHub> _hubContext;
    private readonly ProjectionService _projectionService;
    private readonly ILogger<StreamNotifier> _logger;

    public StreamNotifier(
        IHubContext<StreamHub> hubContext,
        ProjectionService projectionService,
        ILogger<StreamNotifier> logger)
    {
        _hubContext = hubContext;
        _projectionService = projectionService;
        _logger = logger;
    }

    // Called once on app startup. Wires the StateChanged subscription.
    internal void Start()
    {
        _projectionService.StateChanged += OnProjectionStateChanged;
        _logger.LogInformation("Stream notifier started");
    }

    // Routes state changes to the stream's SignalR group.
    private void OnProjectionStateChanged(
        string streamId,
        ProjectionState state,
        ProjectionChange change)
    {
        // Fire-and-forget: this runs on the engine's thread, and IHubContext
        // is thread-safe, so there is nothing to marshal and nothing to await.
        _ = _hubContext.Clients
            .Group($"stream-{streamId}")
            .SendAsync("ProjectionStateChanged", streamId, state, change, CancellationToken.None);

        _logger.LogDebug("Pushed projection state change for stream {StreamId}", streamId);
    }
}
