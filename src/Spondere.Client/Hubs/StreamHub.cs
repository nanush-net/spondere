using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Spondere.Client.Config;
using Spondere.Client.Projections;
using Spondere.Client.Services;
using Spondere.Client.Services.Config;
using Spondere.Client.Services.Entities;
using Spondere.Client.Services.Projections;
using Spondere.Client.Services.Runs;
using Spondere.Core.Config;
using Spondere.Core.Entities;

namespace Spondere.Client.Hubs;

/// <summary>The hub the browser holds for one stream's viewport.</summary>
/// <remarks>
/// The scope is per stream: projection state, token streaming, and run state belong to one open viewport, which
/// joins a group named for its stream. The hub is a thin pass-through to the client services.
/// </remarks>
[Authorize]
public sealed class StreamHub : Hub
{
    private readonly ProjectionService _projectionService;
    private readonly RunService _runService;
    private readonly ConfigService _configService;
    private readonly EntityService _entityService;

    public StreamHub(
        ProjectionService projectionService,
        RunService runService,
        ConfigService configService,
        EntityService entityService)
    {
        _projectionService = projectionService;
        _runService = runService;
        _configService = configService;
        _entityService = entityService;
    }

    /// <summary>Joins the stream's group, activates its projections, and returns their current state.</summary>
    /// <remarks>
    /// One call subscribes the browser and hands it the initial state of every projection together.
    /// The browser names the stream only. Which projections that stream runs is the client process's answer: it
    /// resolves the association from the archetype, so the browser never decides what a stream projects.
    /// </remarks>
    /// <param name="streamId">Id of the stream to subscribe to.</param>
    /// <returns>The state per projection id, or null when the stream has no projections. Never fails on a missing stream.</returns>
    public async Task<IReadOnlyDictionary<string, ProjectionState>?> SubscribeProjection(string streamId)
    {
        CancellationToken ct = Context.ConnectionAborted;
        await Groups.AddToGroupAsync(Context.ConnectionId, $"stream-{streamId}", ct);
        await _projectionService.ActivateAsync(streamId, ct);

        IReadOnlyDictionary<string, ProjectionState> states = _projectionService.GetStates(streamId);
        return states.Count == 0 ? null : states;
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

    /// <summary>Fires a projection input control on a stream.</summary>
    /// <remarks>
    /// The browser sends the control's id and its payload, and never a trigger node id: resolving the control to
    /// the node is the client process's job, and the binding structure stays behind this boundary.
    /// The runtime is built on demand, so the browser needs no start call before the first fire.
    /// </remarks>
    /// <param name="streamId">Id of the stream to fire on.</param>
    /// <param name="controlId">Id of the projection input control that fired.</param>
    /// <param name="payload">Payload for the control, or null.</param>
    /// <returns>The fire result. Never null.</returns>
    public Task<FireControlReport> FireControl(string streamId, string controlId, object? payload)
        => _runService.FireControlAsync(streamId, controlId, payload, Context.ConnectionAborted);

    /// <summary>Stops a stream's run.</summary>
    /// <param name="streamId">Id of the stream to stop.</param>
    /// <returns>A task that completes when the stop was requested.</returns>
    public Task StopRun(string streamId)
    {
        _runService.StopRun(streamId);
        return Task.CompletedTask;
    }

    /// <summary>Saves the arrangement of the panes inside a stream's viewport.</summary>
    /// <remarks>
    /// The layout is opaque here: the browser serializes its model and sends the string, and nothing in this
    /// process reads inside it. It rides the stream entity because it is an arrangement of panes the archetype
    /// declares, not a standalone document.
    /// </remarks>
    /// <param name="streamId">Id of the stream to update.</param>
    /// <param name="paneLayout">The arrangement as an opaque JSON string, or null to clear it.</param>
    /// <returns>The updated stream, or null when it no longer exists.</returns>
    public Task<EventStream?> UpdateStreamPaneLayout(string streamId, string? paneLayout)
        => _entityService.UpdateEventStreamPaneLayoutAsync(
            streamId, paneLayout, Context.ConnectionAborted);

    /// <summary>Gets a stream's base and effective profiles.</summary>
    /// <returns>The instance's base profile and the stream's effective profile. Never null.</returns>
    public async Task<StreamConfigDto> GetStreamConfig(string streamId)
    {
        Profile baseProfile =
            (await _configService.GetStreamInstanceAsync(streamId, Context.ConnectionAborted)).Profile;
        Profile effectiveProfile = await _configService.GetStreamEffectiveProfileAsync(streamId, Context.ConnectionAborted);
        return new StreamConfigDto(baseProfile, effectiveProfile);
    }

    /// <summary>Validates a stream's effective profile.</summary>
    /// <remarks>Read-only, so the stream header can warn about an invalid config.</remarks>
    /// <param name="streamId">Id of the stream.</param>
    /// <returns>The issues found. Empty when the profile is valid. Never null.</returns>
    public Task<IReadOnlyList<ConfigIssue>> ValidateStreamConfig(string streamId)
        => _configService.ValidateEffectiveProfileAsync(streamId, Context.ConnectionAborted);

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
        => _configService.RecordConfigOverrideEventAsync(
            streamId, configKey, oldValue, newValue, source, Context.ConnectionAborted);
}
