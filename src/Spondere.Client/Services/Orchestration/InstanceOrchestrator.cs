using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Triggers;
using Spondere.Client.Events;
using Spondere.Client.Services.Entities;
using Spondere.Client.Services.Runs;
using Spondere.Core.Content;
using Spondere.Core.Entities;
using Spondere.Core.Events;
using Spondere.Core.Persistence;
using Spondere.Core.Policy;

namespace Spondere.Client.Services.Orchestration;

/// <summary>Dispatches work to workers and delivers their replies to the manager.</summary>
/// <remarks>
/// One instance serves every stream. One cycle is held per open dispatch, keyed by the worker stream; a dispatch
/// to a stream that has a cycle in flight fails rather than racing the open one. The cycle closes and is evicted
/// when the worker's run completes or aborts.
/// Cycle state is in memory. A restart loses open cycles; no reply is delivered for them.
/// Instance and stream ids travel truncated to <see cref="ShortIdLength"/> characters on the wire; full ids stay internal.
/// The gate authorizes the dispatch; the orchestrator performs no authorization. It re-reads the grants only to map
/// a fragment target to the stream the gate let through; it never second-guesses that decision.
/// The manager's dispatched payload is stamped "[Message from {instance} ID: {id}, stream: {name}, stream ID: {id}]"; the worker's reply is stamped "[Reply from ...]" the same way.
/// Dispatch and reply invocations carry the <see cref="TriggerKeys.InstanceMessage"/> trigger key so the message reads as a user input in the receiving graph's context.
/// A reply is built only from inference events recorded after the dispatch was issued; a worker that produced none delivers the failure reply.
/// </remarks>
internal sealed class InstanceOrchestrator : IInstanceOrchestrator
{
    /// <summary>How many characters of a stream id travel outside the process.</summary>
    private const int ShortIdLength = 6;

    private readonly EntityService _entityService;
    private readonly RunService _runService;
    private readonly IPolicyStore<DispatchRule> _dispatchPolicyStore;
    private readonly IEventStreamStore _eventStreamStore;
    private readonly IContentStore _contentStore;
    private readonly EventBusRegistry _busRegistry;
    private readonly ILogger<InstanceOrchestrator> _logger;

    /// <summary>The open dispatch cycles, keyed by worker stream id.</summary>
    private readonly ConcurrentDictionary<string, DispatchCycle> _cycles = new(StringComparer.Ordinal);

    internal InstanceOrchestrator(
        EntityService entityService,
        RunService runService,
        IPolicyStore<DispatchRule> dispatchPolicyStore,
        IEventStreamStore eventStreamStore,
        IContentStore contentStore,
        EventBusRegistry busRegistry,
        ILogger<InstanceOrchestrator> logger)
    {
        _entityService = entityService;
        _runService = runService;
        _dispatchPolicyStore = dispatchPolicyStore;
        _eventStreamStore = eventStreamStore;
        _contentStore = contentStore;
        _busRegistry = busRegistry;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<DispatchResult> DispatchAsync(string managerStreamId, DispatchRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        bool hasInstance = !string.IsNullOrWhiteSpace(request.TargetInstanceId);
        bool hasStream = !string.IsNullOrWhiteSpace(request.TargetStreamId);
        if (hasInstance == hasStream)
            return DispatchFailure("Exactly one of a target instance id or a target stream id must be set.");

        if (string.IsNullOrWhiteSpace(request.Work))
            return DispatchFailure("The dispatch carries no work payload.");

        // Unreachable on the gated path; a guard for a stream deleted between the gate and the dispatch.
        EventStream? managerStream = await _entityService.GetEventStreamAsync(managerStreamId, cancellationToken);
        if (managerStream is null)
            return DispatchFailure($"Manager stream '{managerStreamId}' not found.");

        TargetResolution target = await ResolveTargetAsync(managerStream, request, cancellationToken);
        if (target.Stream is null)
            return DispatchFailure(target.Error!);

        EventStream workerStream = target.Stream;

        Archetype? workerArchetype = await ResolveArchetypeAsync(workerStream.Id, cancellationToken);
        if (workerArchetype?.EntryNodeId is not { } entryNodeId)
            return DispatchFailure($"The archetype behind stream '{workerStream.Id}' declares no entry node; it cannot receive a dispatch.");

        Instance? managerInstance = await _entityService.GetInstanceAsync(managerStream.InstanceRef, cancellationToken);
        if (managerInstance is null)
            return DispatchFailure($"Manager stream '{managerStream.Id}' has no resolvable instance; the dispatch cannot be stamped.");

        Instance? workerInstance = await _entityService.GetInstanceAsync(workerStream.InstanceRef, cancellationToken);
        if (workerInstance is null)
            return DispatchFailure($"Worker stream '{workerStream.Id}' has no resolvable instance; the dispatch cannot be stamped.");

        string stampedWork = StampMessage(managerStream, managerInstance, request.Work);

        // The subscription is taken before the invocation, so an event from an already-running worker cannot be missed;
        // the tally registration uses TryAdd so a stream with an open cycle rejects the dispatch instead of overwriting it.
        long dispatchSeq = await ReadTipSeqAsync(workerStream.Id, cancellationToken);
        IDisposable subscription = _busRegistry.GetOrCreate(workerStream.Id).Subscribe(OnStreamEvent);
        DispatchCycle cycle = new(
            managerStreamId, workerStream.Id, workerStream.Name,
            subscription, dispatchSeq,
            workerInstance.Id, DisplayName(workerInstance));
        if (!_cycles.TryAdd(workerStream.Id, cycle))
        {
            subscription.Dispose();
            return DispatchFailure($"Worker stream '{ShortId(workerStream.Id)}' already has a dispatch in flight. Its reply will arrive as a new message - do not retry. If you have other work that does not depend on the reply, continue it now; otherwise, end your turn and wait.", workerInstance);
        }

        TriggerInvokeReport invoke = await _runService.InvokeTriggerNodeAsync(workerStream.Id, entryNodeId, stampedWork, cancellationToken, TriggerKeys.InstanceMessage);
        if (invoke.Status == TriggerInvokeStatus.Failed)
        {
            TryTakeCycle(workerStream.Id);
            return DispatchFailure(invoke.Error ?? "The worker's entry node could not be invoked.", workerInstance);
        }

        _logger.LogInformation(
            "Dispatched from stream {ManagerStreamId} to worker stream {WorkerStreamId}",
            managerStreamId, workerStream.Id);

        return new DispatchResult
        {
            Status = DispatchStatus.Dispatched,
            StreamId = ShortId(workerStream.Id),
            StreamName = workerStream.Name,
            InstanceId = workerInstance.Id,
            InstanceName = DisplayName(workerInstance),
        };
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DispatchTarget>> ListDispatchTargetsAsync(string managerStreamId, CancellationToken cancellationToken)
    {
        EventStream? managerStream = await _entityService.GetEventStreamAsync(managerStreamId, cancellationToken);
        if (managerStream is null)
        {
            _logger.LogWarning("Cannot list dispatch targets: stream {ManagerStreamId} not found", managerStreamId);
            return [];
        }

        Instance? managerInstance = await _entityService.GetInstanceAsync(managerStream.InstanceRef, cancellationToken);
        if (managerInstance is null)
        {
            _logger.LogWarning("Cannot list dispatch targets: instance {InstanceId} not found", managerStream.InstanceRef);
            return [];
        }

        IReadOnlyList<DispatchRule> grants = await _dispatchPolicyStore.ReadAsync(managerInstance.Id, cancellationToken);

        List<DispatchTarget> targets = [];
        foreach (DispatchRule grant in grants)
        {
            Instance? granted = await _entityService.GetInstanceAsync(grant.InstanceId, cancellationToken);
            if (granted is null)
            {
                _logger.LogWarning("Dispatch grant names instance {InstanceId}, which does not exist; it is omitted", grant.InstanceId);
                continue;
            }

            targets.Add(new DispatchTarget { InstanceId = granted.Id, Name = granted.Name ?? granted.Id, Description = granted.Description });
        }

        return targets;
    }

    /// <summary>Resolves the target and creates the worker stream when the target is an instance.</summary>
    /// <remarks>
    /// A full stream id was authorized by the gate and is fetched directly. A fragment names no stream until the
    /// grants are known, so it is matched against the streams of the granted instances — the same rule the gate
    /// applied, repeated only because the gate does not return which stream it resolved.
    /// An instance target creates a stream named "Task from {manager stream name}" on the manager stream's project.
    /// </remarks>
    private async Task<TargetResolution> ResolveTargetAsync(EventStream managerStream, DispatchRequest request, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.TargetInstanceId))
        {
            Instance? instance = await _entityService.GetInstanceAsync(request.TargetInstanceId, cancellationToken);
            if (instance is null)
                return TargetResolution.Fail($"Instance '{request.TargetInstanceId}' not found.");

            EventStream created = await _entityService.CreateEventStreamAsync(
                $"Task from {managerStream.Name}",
                instance.Id,
                managerStream.ProjectRef,
                cancellationToken);
            return TargetResolution.Ok(created);
        }

        string target = request.TargetStreamId!;
        EventStream? exact = await _entityService.GetEventStreamAsync(target, cancellationToken);
        if (exact is not null)
            return TargetResolution.Ok(exact);

        Instance? managerInstance = await _entityService.GetInstanceAsync(managerStream.InstanceRef, cancellationToken);
        if (managerInstance is null)
            return TargetResolution.Fail($"Instance '{managerStream.InstanceRef}' not found.");

        IReadOnlyList<DispatchRule> grants = await _dispatchPolicyStore.ReadAsync(managerInstance.Id, cancellationToken);
        foreach (DispatchRule grant in grants)
        {
            IReadOnlyList<EventStream> streams = await _entityService.ListEventStreamsAsync(grant.InstanceId, null, cancellationToken);
            EventStream? match = streams.FirstOrDefault(stream => stream.Id.Contains(target, StringComparison.Ordinal));
            if (match is not null)
                return TargetResolution.Ok(match);
        }

        return TargetResolution.Fail($"No stream of a granted instance matches '{target}'.");
    }

    /// <summary>Resolves the archetype of a stream's instance, or null when any hop is missing.</summary>
    private async Task<Archetype?> ResolveArchetypeAsync(string streamId, CancellationToken cancellationToken)
    {
        EventStream? stream = await _entityService.GetEventStreamAsync(streamId, cancellationToken);
        if (stream is null)
            return null;

        Instance? instance = await _entityService.GetInstanceAsync(stream.InstanceRef, cancellationToken);
        if (instance is null)
            return null;

        return await _entityService.GetArchetypeAsync(instance.ArchetypeRef, cancellationToken);
    }

    /// <summary>Delivers the reply for an event on a worker stream.</summary>
    /// <remarks>A completed run delivers the reply. An aborted run delivers a failure reply. Events with no open cycle are ignored.</remarks>
    private void OnStreamEvent(string streamId, EventEnvelope envelope)
    {
        if (envelope.Type is not (StructuralEventTypes.RunCompleted or StructuralEventTypes.RunAborted))
            return;

        DispatchCycle? cycle = TryTakeCycle(streamId);
        if (cycle is null)
            return;

        _ = Task.Run(() => DeliverReplyAsync(cycle, envelope.Type, CancellationToken.None));
    }

    /// <summary>Stamps the reply body and invokes the manager's entry node.</summary>
    /// <remarks>
    /// A run whose last inference content and last inference partial are both missing or non-text delivers a failure reply instead of silence.
    /// An aborted run delivers its partial content when it produced any.
    /// A failure to deliver is logged; the worker's output is not recoverable after the cycle is evicted.
    /// </remarks>
    private async Task DeliverReplyAsync(DispatchCycle cycle, string terminalEventType, CancellationToken cancellationToken)
    {
        try
        {
            string? text = await ReadLastInferenceTextAsync(cycle.WorkerStreamId, cycle.DispatchSeq, cancellationToken);
            string body = text
                ?? (terminalEventType == StructuralEventTypes.RunCompleted
                    ? "The worker completed without producing reply content."
                    : "The worker's run aborted before producing a reply.");

            string stamped = StampReply(cycle, body);

            Archetype? managerArchetype = await ResolveArchetypeAsync(cycle.ManagerStreamId, cancellationToken);
            if (managerArchetype?.EntryNodeId is not { } entryNodeId)
            {
                _logger.LogError(
                    "Manager stream {ManagerStreamId} has no entry node; the reply from {WorkerStreamId} was not delivered",
                    cycle.ManagerStreamId, cycle.WorkerStreamId);
                return;
            }

            TriggerInvokeReport invoke = await _runService.InvokeTriggerNodeAsync(
                cycle.ManagerStreamId, entryNodeId, stamped, cancellationToken, TriggerKeys.InstanceMessage);
            if (invoke.Status == TriggerInvokeStatus.Failed)
                _logger.LogError(
                    "Reply from {WorkerStreamId} to manager stream {ManagerStreamId} failed: {Error}",
                    cycle.WorkerStreamId, cycle.ManagerStreamId, invoke.Error);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception,
                "Reply from {WorkerStreamId} to manager stream {ManagerStreamId} failed",
                cycle.WorkerStreamId, cycle.ManagerStreamId);
        }
    }

    /// <summary>Reads the last inference content on a stream as text.</summary>
    /// <remarks>
    /// Only inference events recorded after <paramref name="afterSeq"/> are read; events at or before it belong to before the dispatch.
    /// An aborted run's unfinished inference is read from its last inference partial; the newest of the two wins.
    /// </remarks>
    /// <param name="streamId">Id of the worker stream to read.</param>
    /// <param name="afterSeq">Sequence number of the dispatch-time tape position; events at or before it are skipped.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The concatenated text, or null when no inference content or inference partial was recorded after <paramref name="afterSeq"/>, or none of it is text.</returns>
    private async Task<string?> ReadLastInferenceTextAsync(string streamId, long afterSeq, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> lines = await _eventStreamStore.ReadAfterAsync(streamId, afterSeq, cancellationToken);

        for (int i = lines.Count - 1; i >= 0; i--)
        {
            EventEnvelope? envelope = JsonSerializer.Deserialize<EventEnvelope>(lines[i], SpondereJson.Options);
            if (envelope?.Type is not (SemanticEventTypes.InferenceContent or SemanticEventTypes.InferencePartial))
                continue;

            List<string> parts = [];
            foreach (ContentInfo info in envelope.ContentInfos ?? [])
            {
                if (info.MediaType != MediaType.Text)
                    continue;

                ReadOnlyMemory<byte>? content = await _contentStore.GetAsync(info.ContentRef, cancellationToken);
                if (content is null)
                {
                    _logger.LogWarning("Inference content {ContentRef} on stream {StreamId} is missing from the content store", info.ContentRef, streamId);
                    continue;
                }

                parts.Add(Encoding.UTF8.GetString(content.Value.Span));
            }

            return parts.Count > 0 ? string.Join("\n", parts) : null;
        }

        return null;
    }

    /// <summary>Reads the sequence number of the last event on a stream.</summary>
    /// <returns>The highest sequence number on the tape, or 0 when the stream holds no event.</returns>
    private async Task<long> ReadTipSeqAsync(string streamId, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> lines = await _eventStreamStore.ReadAllAsync(streamId, cancellationToken);

        long tip = 0;
        foreach (string line in lines)
        {
            EventEnvelope? envelope = JsonSerializer.Deserialize<EventEnvelope>(line, SpondereJson.Options);
            if (envelope?.Seq is { } seq && seq > tip)
                tip = seq;
        }

        return tip;
    }

    /// <summary>Builds the stamp for a message from the manager to a worker.</summary>
    private static string StampMessage(EventStream managerStream, Instance managerInstance, string body)
        => $"[Message from {DisplayName(managerInstance)}, ID: {ShortId(managerInstance.Id)}, stream: {managerStream.Name}, stream ID: {ShortId(managerStream.Id)}] {body}";

    /// <summary>Builds the stamp for a reply from a worker to the manager.</summary>
    private static string StampReply(DispatchCycle cycle, string body)
        => $"[Reply from {cycle.WorkerInstanceName}, ID: {ShortId(cycle.WorkerInstanceId)}, stream: {cycle.WorkerName}, stream ID: {ShortId(cycle.WorkerStreamId)}] {body}";

    /// <summary>The instance's display name, falling back to its id when no name is set.</summary>
    private static string DisplayName(Instance instance) => instance.Name ?? instance.Id;

    /// <summary>Truncates a stream id to <see cref="ShortIdLength"/> characters.</summary>
    private static string ShortId(string streamId)
        => streamId.Length <= ShortIdLength ? streamId : streamId[..ShortIdLength];

    /// <summary>Removes a cycle from the tally and disposes its bus subscription.</summary>
    private DispatchCycle? TryTakeCycle(string workerStreamId)
    {
        if (!_cycles.TryRemove(workerStreamId, out DispatchCycle? cycle))
            return null;

        cycle.Subscription.Dispose();
        return cycle;
    }

    /// <summary>A failure result carrying the reason, and the worker instance when one was resolved.</summary>
    private static DispatchResult DispatchFailure(string error, Instance? workerInstance = null)
        => new()
        {
            Status = DispatchStatus.Failed,
            Error = error,
            InstanceId = workerInstance?.Id,
            InstanceName = workerInstance is null ? null : DisplayName(workerInstance),
        };

    /// <summary>One open dispatch cycle, keyed in the tally by worker stream id.</summary>
    /// <param name="ManagerStreamId">The stream the reply is delivered to.</param>
    /// <param name="WorkerStreamId">The worker's stream; the tally key.</param>
    /// <param name="WorkerName">The worker stream's display name, for the reply stamp.</param>
    /// <param name="Subscription">The worker stream bus subscription; disposed when the cycle closes.</param>
    /// <param name="DispatchSeq">The worker stream's tape position when the dispatch was issued; reply content must postdate it.</param>
    /// <param name="WorkerInstanceId">The worker instance's id, for the reply stamp.</param>
    /// <param name="WorkerInstanceName">The worker instance's display name, for the reply stamp.</param>
    private sealed record DispatchCycle(
        string ManagerStreamId,
        string WorkerStreamId,
        string WorkerName,
        IDisposable Subscription,
        long DispatchSeq,
        string WorkerInstanceId,
        string WorkerInstanceName);

    /// <summary>The outcome of resolving a dispatch target.</summary>
    private sealed record TargetResolution
    {
        /// <summary>The resolved worker stream to invoke. Null when resolution failed.</summary>
        public EventStream? Stream { get; private init; }

        /// <summary>Why resolution failed. Null on success.</summary>
        public string? Error { get; private init; }

        /// <summary>A resolved target.</summary>
        public static TargetResolution Ok(EventStream stream) => new() { Stream = stream };

        /// <summary>An unresolvable target, with the reason.</summary>
        public static TargetResolution Fail(string error) => new() { Error = error };
    }
}
