using Microsoft.AspNetCore.SignalR;
using Spondere.Client.Projections;
using Spondere.Client.Services;
using Spondere.Core.Config;

namespace Spondere.Client.Hubs;

/// <summary>The hub the browser holds for one stream's viewport.</summary>
/// <remarks>
/// The scope is per stream: projection state, token streaming, and run state belong to one open viewport, which
/// joins a group named for its stream. The hub is a thin pass-through to the client services.
/// </remarks>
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

    /// <summary>Joins the stream's group, activates the projection, and returns the current state.</summary>
    /// <remarks>One call subscribes the browser and hands it the initial state together.</remarks>
    /// <param name="streamId">Id of the stream to subscribe to.</param>
    /// <returns>The projection's current state, or null when the stream has no projection. Never fails on a missing stream.</returns>
    public async Task<ProjectionState?> SubscribeProjection(string streamId)
    {
        CancellationToken ct = Context.ConnectionAborted;
        await Groups.AddToGroupAsync(Context.ConnectionId, $"stream-{streamId}", ct);
        await _projectionService.ActivateAsync(streamId, ct);
        return _projectionService.GetState(streamId);
    }

    /// <summary>Deactivates the projection and leaves the stream's group.</summary>
    /// <param name="streamId">Id of the stream to unsubscribe from.</param>
    /// <returns>A task that completes when the projection is deactivated and the group is left.</returns>
    public async Task UnsubscribeProjection(string streamId)
    {
        CancellationToken ct = Context.ConnectionAborted;
        await _projectionService.DeactivateAsync(streamId, ct);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"stream-{streamId}", ct);
    }

    /// <summary>Resolves a content reference to its bytes.</summary>
    /// <param name="contentRef">Reference to resolve.</param>
    /// <returns>The content as text, or null when the reference does not resolve.</returns>
    public Task<string?> ResolveContent(string contentRef)
        => _projectionService.ResolveContentAsync(contentRef, Context.ConnectionAborted);

    /// <summary>Starts a run of an instance on a stream.</summary>
    /// <param name="streamId">Id of the stream to run on.</param>
    /// <param name="instanceId">Id of the instance to run.</param>
    /// <returns>The run start result. Never null.</returns>
    public Task<RunStartResult> StartRun(string streamId, string instanceId)
        => _runService.StartRunAsync(streamId, instanceId, Context.ConnectionAborted);

    /// <summary>Invokes a trigger on a running stream.</summary>
    /// <param name="streamId">Id of the stream.</param>
    /// <param name="payload">Payload for the trigger, or null.</param>
    /// <returns>The invocation result. Never null.</returns>
    public Task<RunInvokeResult> InvokeTrigger(string streamId, string? payload)
        => Task.FromResult(_runService.InvokeTrigger(streamId, payload));

    /// <summary>Stops a stream's run.</summary>
    /// <param name="streamId">Id of the stream to stop.</param>
    /// <returns>A task that completes when the stop was requested.</returns>
    public Task StopRun(string streamId)
    {
        _runService.StopRun(streamId);
        return Task.CompletedTask;
    }

    /// <summary>Gets a stream's effective config.</summary>
    /// <returns>The base profile, the recorded overrides, and the effective profile. Never null.</returns>
    public Task<StreamConfigDto> GetStreamConfig(string streamId)
        => _streamConfigService.GetStreamConfigAsync(streamId, Context.ConnectionAborted);

    /// <summary>Validates a stream's effective profile.</summary>
    /// <remarks>Read-only, so the stream header can warn about an invalid config.</remarks>
    /// <param name="streamId">Id of the stream.</param>
    /// <returns>The issues found. Empty when the profile is valid. Never null.</returns>
    public Task<IReadOnlyList<ConfigIssueDto>> ValidateStreamConfig(string streamId)
        => _streamConfigService.ValidateEffectiveProfileAsync(streamId, Context.ConnectionAborted);

    /// <summary>Records a config override on the stream's tape.</summary>
    /// <remarks>The override belongs to the stream and is independent of any run.</remarks>
    /// <param name="streamId">Id of the stream.</param>
    /// <param name="configKey">The config key the override applies to.</param>
    /// <param name="oldValue">The previous value, or null.</param>
    /// <param name="newValue">The new value, or null.</param>
    /// <param name="source">The source the override resolves through, or null to keep the existing entry's source.</param>
    /// <returns>A task that completes when the override is recorded.</returns>
    public Task ApplyConfigOverride(
        string streamId,
        string configKey,
        object? oldValue,
        object? newValue,
        ConfigSource? source)
        => _streamConfigService.ApplyConfigOverrideAsync(
            streamId, configKey, oldValue, newValue, source, Context.ConnectionAborted);
}
