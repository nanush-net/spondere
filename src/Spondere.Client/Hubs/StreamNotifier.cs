using Microsoft.AspNetCore.SignalR;
using Spondere.Client.Projections;
using Spondere.Client.Services;
using Spondere.Client.Services.Projections;

namespace Spondere.Client.Hubs;

/// <summary>Bridges projection state changes to the browsers watching a stream.</summary>
/// <remarks>
/// Subscribes to the projection service once and routes each change to the stream's SignalR group, which keeps
/// the projection service free of SignalR dependencies. The hub context is thread-safe, so it can be called
/// from any thread without marshalling.
/// </remarks>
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

    /// <summary>Wires the state change subscription.</summary>
    /// <remarks>Called once at startup.</remarks>
    internal void Start()
    {
        _projectionService.StateChanged += OnProjectionStateChanged;
        _logger.LogInformation("Stream notifier started");
    }

    /// <summary>Routes a state change to the stream's group.</summary>
    /// <remarks>Runs on the engine's thread. The send is fire-and-forget: the hub context is thread-safe, so nothing is marshalled and nothing is awaited.</remarks>
    /// <param name="streamId">Id of the stream the change belongs to.</param>
    /// <param name="projectionId">Id of the projection the change belongs to.</param>
    /// <param name="state">The projection's new state, or null for a delta change.</param>
    /// <param name="change">What changed in the state.</param>
    private void OnProjectionStateChanged(
        string streamId,
        string projectionId,
        ProjectionState? state,
        ProjectionChange change)
    {
        _ = _hubContext.Clients
            .Group($"stream-{streamId}")
            .SendAsync("ProjectionStateChanged", streamId, projectionId, state, change, CancellationToken.None);

        //_logger.LogDebug(
        //    "Pushed projection state change for stream {StreamId} projection {ProjectionId}",
        //    streamId, projectionId);
    }
}
