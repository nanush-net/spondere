using Microsoft.AspNetCore.SignalR;
using Spondere.Client.Services;
using Spondere.Client.Services.Runs;

namespace Spondere.Client.Hubs;

/// <summary>Bridges run state changes to every connected browser.</summary>
internal sealed class RunNotifier
{
    private readonly IHubContext<RunHub> _hubContext;
    private readonly RunService _runService;
    private readonly ILogger<RunNotifier> _logger;

    public RunNotifier(
        IHubContext<RunHub> hubContext,
        RunService runService,
        ILogger<RunNotifier> logger)
    {
        _hubContext = hubContext;
        _runService = runService;
        _logger = logger;
    }

    /// <summary>Wires the run and runtime lifecycle subscriptions.</summary>
    internal void Start()
    {
        _runService.RunStateChanged += OnRunStateChanged;
        _runService.RuntimeStateChanged += OnRuntimeStateChanged;
        _runService.RuntimeStaleChanged += OnRuntimeStaleChanged;
        _logger.LogInformation("Run notifier started");
    }

    /// <summary>Broadcasts a run state change to every browser.</summary>
    private void OnRunStateChanged(string streamId, string status)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("StreamStatusChanged", streamId, status, CancellationToken.None);

        _logger.LogDebug("Pushed run status {Status} for stream {StreamId}", status, streamId);
    }

    /// <summary>Broadcasts a runtime lifecycle change to every browser.</summary>
    private void OnRuntimeStateChanged(string streamId, bool exists)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("RuntimeStateChanged", streamId, exists, CancellationToken.None);

        _logger.LogDebug("Pushed runtime state {Exists} for {StreamId}", exists, streamId);
    }

    /// <summary>Broadcasts a runtime staleness change to every browser.</summary>
    private void OnRuntimeStaleChanged(string streamId, bool stale)
    {
        _ = _hubContext.Clients
            .All
            .SendAsync("RuntimeStaleChanged", streamId, stale, CancellationToken.None);

        _logger.LogDebug("Pushed runtime staleness {Stale} for {StreamId}", stale, streamId);
    }
}
