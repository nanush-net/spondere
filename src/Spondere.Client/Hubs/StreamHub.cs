using Microsoft.AspNetCore.SignalR;
using Spondere.Client.Projections;
using Spondere.Client.Services;

namespace Spondere.Client.Hubs;

// Per-stream scope hub. Group "stream-{streamId}" per open viewport.
// Thin pass-through to ProjectionService and RunService.
// (D-UI-045: per-stream scope - projection state, token streaming, run state.)
public sealed class StreamHub : Hub
{
    private readonly ProjectionService _projectionService;
    private readonly RunService _runService;
    private readonly StreamConfigService _streamConfigService;

    public StreamHub(ProjectionService projectionService, RunService runService, StreamConfigService streamConfigService)
    {
        _projectionService = projectionService;
        _runService = runService;
        _streamConfigService = streamConfigService;
    }

    // --- Projection ---

    // Join group, activate engine, return initial state snapshot.
    // One call: the browser gets subscription + initial state atomically.
    public async Task<ProjectionState?> SubscribeProjection(string streamId)
    {
        CancellationToken ct = Context.ConnectionAborted;
        await Groups.AddToGroupAsync(Context.ConnectionId, $"stream-{streamId}", ct);
        await _projectionService.ActivateAsync(streamId, ct);
        return _projectionService.GetState(streamId);
    }

    // Leave group, deactivate engine.
    public async Task UnsubscribeProjection(string streamId)
    {
        CancellationToken ct = Context.ConnectionAborted;
        await _projectionService.DeactivateAsync(streamId, ct);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"stream-{streamId}", ct);
    }

    public Task<string?> ResolveContent(string contentRef)
        => _projectionService.ResolveContentAsync(contentRef, Context.ConnectionAborted);

    // --- Run lifecycle ---

    public Task<RunStartResult> StartRun(string streamId, string instanceId)
        => _runService.StartRunAsync(streamId, instanceId, Context.ConnectionAborted);

    public Task<RunInvokeResult> InvokeTrigger(string streamId, string? payload)
        => Task.FromResult(_runService.InvokeTrigger(streamId, payload));

    public Task StopRun(string streamId)
    {
        _runService.StopRun(streamId);
        return Task.CompletedTask;
    }

    // --- Stream config (per-stream scope) ---

    // Current stream config: base profile + overrides + effective profile.
    public Task<StreamConfigDto> GetStreamConfig(string streamId)
        => _streamConfigService.GetStreamConfigAsync(streamId, Context.ConnectionAborted);

    // Read-only structural validation of the stream's effective profile. Used by
    // the stream header to warn when the config is invalid, mirroring the
    // catalog's instance-row indicator.
    public Task<IReadOnlyList<ConfigIssueDto>> ValidateStreamConfig(string streamId)
        => _streamConfigService.ValidateEffectiveProfileAsync(streamId, Context.ConnectionAborted);

    // Write a ConfigChanged override to the stream tape. Per-stream, run-independent.
    public Task ApplyConfigOverride(string streamId, string configKey, object? oldValue, object? newValue)
        => _streamConfigService.ApplyConfigOverrideAsync(
            streamId, configKey, oldValue, newValue, Context.ConnectionAborted);
}