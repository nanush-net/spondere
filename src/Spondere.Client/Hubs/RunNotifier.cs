using Microsoft.AspNetCore.SignalR;
using Spondere.Client.Services;

namespace Spondere.Client.Hubs;

// Singleton bridge: subscribes to RunService.RunStateChanged once, broadcasts
// StreamStatusChanged to all RosterHub clients. Keeps RunService free of
// SignalR dependencies. Same pattern as RosterNotifier and StreamNotifier.
// (D-UI-045: global scope - run status shown on the roster/status bar.)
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

    // Called once on app startup. Wires the run lifecycle subscription.
    internal void Start()
    {
        _runService.RunStateChanged += OnRunStateChanged;
        _logger.LogInformation("Run notifier started");
    }

    // Broadcasts to all connected browsers. Sends the stream ID alongside the
    // status so the browser merges into the correct entry in its status map.
    private void OnRunStateChanged(string streamId, string status)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("StreamStatusChanged", streamId, status, CancellationToken.None);

        _logger.LogDebug("Pushed run status {Status} for stream {StreamId}", status, streamId);
    }
}
