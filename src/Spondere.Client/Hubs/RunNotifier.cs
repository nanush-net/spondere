using Microsoft.AspNetCore.SignalR;
using Spondere.Client.Services;

namespace Spondere.Client.Hubs;

/// <summary>Bridges run state changes to every connected browser.</summary>
/// <remarks>
/// Subscribes to the run service once and broadcasts to all roster clients, which keeps the run service free of
/// SignalR dependencies. The scope is global: run status reaches every connected browser.
/// </remarks>
internal sealed class RunNotifier
{
    private readonly IHubContext<RosterHub> _hubContext;
    private readonly RunService _runService;
    private readonly ILogger<RunNotifier> _logger;

    public RunNotifier(
        IHubContext<RosterHub> hubContext,
        RunService runService,
        ILogger<RunNotifier> logger)
    {
        _hubContext = hubContext;
        _runService = runService;
        _logger = logger;
    }

    /// <summary>Wires the run lifecycle subscription.</summary>
    /// <remarks>Called once at startup.</remarks>
    internal void Start()
    {
        _runService.RunStateChanged += OnRunStateChanged;
        _logger.LogInformation("Run notifier started");
    }

    /// <summary>Broadcasts a run state change to every browser.</summary>
    /// <remarks>Sends the stream id alongside the status, so the browser merges it into the right entry in its status map.</remarks>
    /// <param name="streamId">Id of the stream the run belongs to.</param>
    /// <param name="status">The run's new status.</param>
    private void OnRunStateChanged(string streamId, string status)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("StreamStatusChanged", streamId, status, CancellationToken.None);

        _logger.LogDebug("Pushed run status {Status} for stream {StreamId}", status, streamId);
    }
}
