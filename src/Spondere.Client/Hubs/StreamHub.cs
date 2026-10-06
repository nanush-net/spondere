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

    public StreamHub(ProjectionService projectionService, RunService runService)
    {
        _projectionService = projectionService;
        _runService = runService;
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

    // --- Token streaming ---

    // SignalR streaming. Returns IAsyncEnumerable<string>.
    // Step 3: placeholder - empty stream that completes immediately.
    // Step 5: wired to IContentStream token feed.
    public IAsyncEnumerable<string> StreamTokens(string streamId)
    {
        // placeholder - step 5 wires IContentStream token feed
        return AsyncEnumerable.Empty<string>();
    }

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
}