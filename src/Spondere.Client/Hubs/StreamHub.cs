using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Projections;
using Spondere.Client.Config;
using Spondere.Client.FileSystem;
using Spondere.Client.Projections;
using Spondere.Client.Services;
using Spondere.Client.Services.Config;
using Spondere.Client.Services.Content;
using Spondere.Client.Services.Entities;
using Spondere.Client.Services.Projections;
using Spondere.Client.Services.Runs;
using Spondere.Client.Services.Tape;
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
    /// <summary>Key of the connection's watched stream ids in <see cref="HubCallerContext.Items"/>.</summary>
    private const string SubscribedStreamsKey = "subscribedStreams";

    private readonly ProjectionService _projectionService;
    private readonly RunService _runService;
    private readonly ConfigService _configService;
    private readonly EntityService _entityService;
    private readonly TapeQueryService _tapeQueryService;
    private readonly FileContentReader _fileContentReader;
    private readonly ContentCacheService _contentCacheService;

    public StreamHub(
        ProjectionService projectionService,
        RunService runService,
        ConfigService configService,
        EntityService entityService,
        TapeQueryService tapeQueryService,
        FileContentReader fileContentReader,
        ContentCacheService contentCacheService)
    {
        _projectionService = projectionService;
        _runService = runService;
        _configService = configService;
        _entityService = entityService;
        _tapeQueryService = tapeQueryService;
        _fileContentReader = fileContentReader;
        _contentCacheService = contentCacheService;
    }

    /// <summary>Joins the stream's group, activates its projections, and returns their current state.</summary>
    /// <remarks>
    /// One call subscribes the browser and hands it the initial state of every projection together.
    /// The browser names the stream only. Which projections that stream runs is the client process's answer: it
    /// resolves the association from the archetype, so the browser never decides what a stream projects.
    /// The connection's reference to the stream is recorded before the activation, so a disconnect releases it
    /// even when the activation fails. A repeated subscribe on one connection holds one reference, not two.
    /// </remarks>
    /// <param name="streamId">Id of the stream to subscribe to.</param>
    /// <returns>The state per projection id, or null when the stream has no projections. Never fails on a missing stream.</returns>
    public async Task<IReadOnlyDictionary<string, ProjectionState>?> SubscribeProjection(string streamId)
    {
        CancellationToken ct = Context.ConnectionAborted;
        await Groups.AddToGroupAsync(Context.ConnectionId, $"stream-{streamId}", ct);

        if (TrackStreamSubscription(streamId))
        {
            try
            {
                await _projectionService.ActivateAsync(streamId, ct);
            }
            catch
            {
                // The activation counts the caller before it does any work, so a failed attempt still holds a
                // reference. Releasing it lets a retry activate the stream instead of finding it already counted.
                UntrackStreamSubscription(streamId);
                await _projectionService.DeactivateAsync(streamId, CancellationToken.None);
                throw;
            }
        }

        IReadOnlyDictionary<string, ProjectionState> states =
            await _projectionService.GetStatesAsync(streamId, ct);
        return states.Count == 0 ? null : states;
    }

    /// <summary>Leaves the stream's group and releases this connection's reference to it.</summary>
    /// <remarks>
    /// A connection that holds no reference releases nothing: an unsubscribe without a subscribe must not release
    /// another connection's reference. The projections deactivate only when no connection holds a reference.
    /// The release runs uncancelled: the connection's token is already cancelled once the connection is gone, and
    /// a cancelled wait would skip the release and leave the engines active with no viewer.
    /// </remarks>
    /// <param name="streamId">Id of the stream to unsubscribe from.</param>
    /// <returns>A task that completes when the reference is released and the group is left.</returns>
    public async Task UnsubscribeProjection(string streamId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"stream-{streamId}", Context.ConnectionAborted);

        if (UntrackStreamSubscription(streamId))
            await _projectionService.DeactivateAsync(streamId, CancellationToken.None);
    }

    /// <summary>Releases the stream references the closed connection still held.</summary>
    /// <remarks>
    /// Runs uncancelled: <see cref="HubCallerContext.ConnectionAborted"/> is already cancelled here, and a cancelled
    /// wait would skip the release. A stream another connection still watches keeps its projections.
    /// </remarks>
    /// <param name="exception">The exception that closed the connection, or null when it closed without one.</param>
    /// <returns>A task that completes when every stream the connection watched is released.</returns>
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (Context.Items[SubscribedStreamsKey] is HashSet<string> streamIds)
        {
            foreach (string streamId in streamIds)
                await _projectionService.DeactivateAsync(streamId, CancellationToken.None);
        }

        await base.OnDisconnectedAsync(exception);
    }

    /// <summary>Records the connection as a viewer of the stream.</summary>
    /// <remarks>A connection holds one reference per stream, however many times it subscribes to it.</remarks>
    /// <param name="streamId">Id of the stream being watched.</param>
    /// <returns>True when the stream was not recorded for this connection yet; false when it already was.</returns>
    private bool TrackStreamSubscription(string streamId)
    {
        if (Context.Items[SubscribedStreamsKey] is not HashSet<string> streamIds)
        {
            streamIds = [];
            Context.Items[SubscribedStreamsKey] = streamIds;
        }

        return streamIds.Add(streamId);
    }

    /// <summary>Forgets the connection's reference to the stream.</summary>
    /// <param name="streamId">Id of the stream to forget.</param>
    /// <returns>True when the connection held a reference to the stream; false when it held none.</returns>
    private bool UntrackStreamSubscription(string streamId) =>
        Context.Items[SubscribedStreamsKey] is HashSet<string> streamIds && streamIds.Remove(streamId);

    /// <summary>Resolves a content reference to displayable data.</summary>
    /// <remarks>
    /// The browser supplies the media type from the content array it holds, because the content store keeps bytes
    /// only. Text content comes back as a string and binary content as base64. A reference an active projection
    /// displays is pinned, so the read is usually a cache hit.
    /// </remarks>
    /// <param name="contentRef">Reference to resolve.</param>
    /// <param name="mediaType">The content's media category.</param>
    /// <returns>The content in its wire form, or null when the reference is empty.</returns>
    /// <exception cref="InvalidOperationException">The reference resolves to nothing, which means the caller holds a dangling content reference.</exception>
    public async Task<ResolvedContentDto?> ResolveContent(string contentRef, MediaType mediaType)
    {
        if (string.IsNullOrEmpty(contentRef))
            return null;

        ReadOnlyMemory<byte> content = await _contentCacheService.GetAsync(contentRef, Context.ConnectionAborted);
        return ResolvedContentDto.From(mediaType, content);
    }

    /// <summary>Gets the projection input controls a stream's viewport renders.</summary>
    /// <remarks>
    /// The kind decides the component the browser renders and the hub method the control fires: the text control
    /// calls <see cref="FireControl"/>, the compound control calls <see cref="FireCompoundControl"/>.
    /// The browser renders what the client process resolves and never reads the binding structure.
    /// </remarks>
    /// <param name="streamId">Id of the stream.</param>
    /// <returns>The controls of the stream's declared projections, in declared order. Empty when the stream declares no projection or its archetype cannot be read. Never null.</returns>
    public async Task<IReadOnlyList<ProjectionControlDto>> GetControls(string streamId)
    {
        IReadOnlyList<ProjectionControlDescriptor> controls =
            await _projectionService.GetControlsAsync(streamId, Context.ConnectionAborted);

        List<ProjectionControlDto> dtos = new(controls.Count);
        foreach (ProjectionControlDescriptor control in controls)
            dtos.Add(ProjectionControlDto.From(control));

        return dtos;
    }

    /// <summary>Searches the stream's tape.</summary>
    /// <remarks>Reads the tape, not the projection's window, so matches include events the window has dropped.</remarks>
    /// <param name="streamId">Id of the stream whose tape to search.</param>
    /// <param name="query">The conditions, the starting sequence number, and the match limit.</param>
    /// <returns>The matches in tape order, the sequence number read to, and whether older events were left unread. Never null.</returns>
    public Task<TapeSearchResult> SearchTape(string streamId, TapeSearchQuery query)
        => _tapeQueryService.SearchAsync(streamId, query, Context.ConnectionAborted);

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

    /// <summary>Fires a compound projection input control: a message and file attachments.</summary>
    /// <remarks>
    /// The browser sends the message text and the paths of the files the user picked. The files are read here,
    /// at the boundary; the payload enters the graph as resolved content and never carries a path.
    /// A file that cannot be read fails the fire with a reason; no part of the message is delivered.
    /// </remarks>
    /// <param name="streamId">Id of the stream to fire on.</param>
    /// <param name="controlId">Id of the projection input control that fired.</param>
    /// <param name="messageText">The message text. May be empty when the firing carries attachments only.</param>
    /// <param name="attachmentPaths">Paths of the files to attach, in the order they attach.</param>
    /// <returns>The fire result. Never null.</returns>
    public async Task<FireControlReport> FireCompoundControl(
        string streamId, string controlId, string messageText, IReadOnlyList<string> attachmentPaths)
    {
        List<ContentPayload> attachments = new(attachmentPaths.Count);
        foreach (string path in attachmentPaths)
        {
            FileContentReadResult read = await _fileContentReader.ReadAsync(path, Context.ConnectionAborted);
            if (read.Payload is null)
                return FireControlReport.Failed(controlId, read.Error!);
            attachments.Add(read.Payload);
        }

        CompoundTriggerPayload payload = new() { MessageText = messageText, Attachments = attachments };
        return await _runService.FireControlAsync(streamId, controlId, payload, Context.ConnectionAborted);
    }

    /// <summary>Stops a stream's run.</summary>
    /// <param name="streamId">Id of the stream to stop.</param>
    /// <returns>A task that completes when the stop was requested.</returns>
    public async Task StopRun(string streamId)
    {
        await _runService.StopRunAsync(streamId);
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
