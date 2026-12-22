using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Triggers;
using Spondere.Core.Entities;
using Spondere.Core.Events;

namespace Spondere.Client.Services.Runs;

public sealed partial class RunService // State
{
    /// <summary>Stops a stream's run.</summary>
    /// <remarks>
    /// When the stream has a runtime, the stop is requested on it. When it does not, the stream's recorded
    /// events are scanned for a run that started and never reached a terminal event, and that run is aborted
    /// on the stream so a stuck run does not stay stuck.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream to stop.</param>
    /// <param name="reason">Reason for the stop, or null.</param>
    public async Task StopRunAsync(string eventStreamId, string? reason = null)
    {
        if (_runtimes.TryGetValue(eventStreamId, out StreamRuntime? streamRuntime))
        {
            try
            {
                streamRuntime.Runtime.RequestStopRun(reason);
                return;
            }
            catch (InvalidOperationException)
            {
                // Runtime exists but has no active run; fall through to the recorded-events fallback.
            }
        }

        await AbortStuckRunAsync(eventStreamId, reason);
    }

    /// <summary>Aborts the stream's stuck run, if its recorded events show one, and fires the pre-abort cleanup.</summary>
    /// <remarks>
    /// A stuck run is one whose <c>RunStarted</c> event has no matching <c>RunCompleted</c> or
    /// <c>RunAborted</c> later in the stream. When none exists the stream is genuinely idle and nothing is
    /// appended. The dead run's trigger nodes cannot execute, so after the <c>RunAborted</c> event is appended,
    /// the pre-abort trigger nodes run in a fresh cleanup run with the pre-terminal phase suppressed, which is
    /// how the graph's cleanup (variable resets and the like) still executes. The cleanup run gets no further
    /// pre-terminal phase of its own.
    /// </remarks>
    private async Task AbortStuckRunAsync(string eventStreamId, string? reason)
    {
        IReadOnlyList<string> lines = await _eventStreamStore.ReadAllAsync(eventStreamId, CancellationToken.None);

        List<Guid> started = [];
        HashSet<Guid> terminated = [];

        foreach (string line in lines)
        {
            EventEnvelope? envelope = JsonSerializer.Deserialize<EventEnvelope>(line, SpondereJson.Options);
            if (envelope?.RunId is not { } runId)
                continue;

            if (envelope.Type == StructuralEventTypes.RunStarted)
                started.Add(runId);
            else if (envelope.Type is StructuralEventTypes.RunCompleted or StructuralEventTypes.RunAborted)
                terminated.Add(runId);
        }

        Guid? stuckRunId = null;
        for (int i = started.Count - 1; i >= 0; i--)
        {
            if (!terminated.Contains(started[i]))
            {
                stuckRunId = started[i];
                break;
            }
        }

        if (stuckRunId is null)
            return;

        EventEnvelope abort = new(
            type: StructuralEventTypes.RunAborted,
            schemaVersion: EventEnvelope.CurrentSchemaVersion,
            timestamp: DateTimeOffset.UtcNow,
            runId: stuckRunId,
            parentRunId: null,
            nodeId: null,
            nodeType: null,
            loopContext: null,
            seq: null,
            data: new { reason },
            contentInfos: null);

        try
        {
            await _busRegistry.GetOrCreate(eventStreamId)
                .AppendAsync(abort, CancellationToken.None)
                .AsTask()
                .WaitAsync(TimeSpan.FromSeconds(1));
        }
        catch (TimeoutException)
        {
            // Event sink hung during abort; the status update below still records the intent.
        }

        // The dead run cannot host its cleanup, so the pre-abort triggers fire in a fresh cleanup run. The
        // cleanup is best effort: a runtime that cannot be built (hash drift, validation failure) means the
        // stream starts with whatever state the crashed run left, which is degradation, not corruption.
        try
        {
            RuntimeProvisionReport built = await CreateRuntimeAsync(eventStreamId, CancellationToken.None);
            if (built.ProvisionStatus == RuntimeProvisionStatus.Failed)
            {
                _logger.LogError(
                    "Stuck run on stream {EventStreamId} was aborted, but the cleanup runtime could not be built: {Error}",
                    eventStreamId, built.Error);
            }
            else if (TryGetStreamRuntime(eventStreamId, out StreamRuntime? streamRuntime))
            {
                foreach (string nodeId in streamRuntime.Runtime.PreRunAbortedTriggerNodeIds)
                    streamRuntime.Runtime.InvokeTriggerNode(nodeId, suppressPreTerminalTriggers: true);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Stuck run cleanup on stream {EventStreamId} failed; the stream is usable but its cleanup did not run", eventStreamId);
        }

        _streamStatuses[eventStreamId] = "Aborted";
        RunStateChanged?.Invoke(eventStreamId, "Aborted");
    }

    /// <summary>Scans every stream the user owns for a stuck run and aborts each one found.</summary>
    /// <remarks>
    /// Reads only the last line of each tape: a stream whose last event is a terminal event is clean and costs
    /// one line read. Anything else falls into <see cref="AbortStuckRunAsync"/>, which does the full scan and,
    /// when a stuck run is found, aborts it and fires the pre-abort cleanup run. Streams whose runtime is
    /// actively running are skipped: a live run's last event is not terminal, but the run is not stuck.
    /// One stream failing does not stop the scan; the failure is logged and the scan moves on.
    /// </remarks>
    /// <param name="cancellationToken">Cancels the scan.</param>
    public async Task ScanForStuckRunsAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<EventStream> streams = await _entityService.ListEventStreamsAsync(null, null, cancellationToken);

        foreach (EventStream stream in streams)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                if (TryGetStreamRuntime(stream.Id, out StreamRuntime? activeRuntime) && activeRuntime.Runtime.HasActiveRun)
                    continue;

                string? lastLine = await _eventStreamStore.ReadLastAsync(stream.Id, cancellationToken);
                if (lastLine is not null)
                {
                    EventEnvelope? last = JsonSerializer.Deserialize<EventEnvelope>(lastLine, SpondereJson.Options);
                    if (last?.Type is StructuralEventTypes.RunCompleted or StructuralEventTypes.RunAborted)
                        continue;
                }

                await AbortStuckRunAsync(stream.Id, "stuck run detected on startup");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Stuck-run scan failed for stream {EventStreamId}", stream.Id);
            }
        }
    }

    /// <summary>Reports whether a stream's runtime has a run in flight.</summary>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <returns>True when the stream has a runtime with a run in flight; false otherwise.</returns>
    public bool HasActiveRun(string eventStreamId)
        => TryGetStreamRuntime(eventStreamId, out StreamRuntime? streamRuntime) && streamRuntime.Runtime.HasActiveRun;

    /// <summary>Reports which streams have a runtime.</summary>
    /// <remarks>The browser seeds its runtime indicators from this on connect, so a refresh shows which streams are live.</remarks>
    /// <returns>The ids of the streams that have a runtime. Empty when none do. Never null.</returns>
    public IReadOnlyList<string> GetRuntimeStreamIds()
        => _runtimes.Keys.ToList();

    /// <summary>Gets the latest run status per stream.</summary>
    /// <remarks>The browser seeds its status map from this on connect, so a refresh or a reconnect reflects the runs already in flight.</remarks>
    /// <returns>The status per stream id. Empty when no run has reported a status. Never null.</returns>
    public IReadOnlyDictionary<string, string> GetStreamStatuses()
        => new Dictionary<string, string>(_streamStatuses);

    private void RaiseRunStateChanged(string eventStreamId, EventEnvelope envelope)
    {
        string? status = RunStatusOf(envelope.Type);
        if (status is null)
            return;

        if (envelope.Type == StructuralEventTypes.RunStarted)
        {
            string? initiator = TryGetStreamRuntime(eventStreamId, out StreamRuntime? started)
                ? started.Runtime.CurrentRunInitiatorKey
                : null;
            _runInitiators[eventStreamId] = initiator;
        }
        else if (IsTerminal(envelope.Type))
        {
            if (envelope.RunId is { } runId)
                _gate.CleanupRun(runId);

            string? initiator = _runInitiators.TryRemove(eventStreamId, out string? key) ? key : null;
            MarkUnreadOnRunEnd(eventStreamId, envelope, initiator);
        }

        _streamStatuses[eventStreamId] = status;
        RunStateChanged?.Invoke(eventStreamId, status);
    }

    /// <summary>Flags a stream unread after its run ends, unless the run is exempt.</summary>
    /// <remarks>
    /// Agent-dispatched runs never flag the stream. A user-initiated stop (a stop request carries no reason,
    /// so the abort carries none either) never flags the stream. Any other ending - a completed run, or an abort
    /// carrying a reason such as a startup recovery - flags the stream unread. The flag is cleared when the user
    /// focuses the stream's tab. The write is fire-and-forget: the run lifecycle must not block on it.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream whose run ended.</param>
    /// <param name="envelope">The terminal envelope the stream emitted.</param>
    /// <param name="initiator">The trigger key of the trigger that started the run, or null when it carried none.</param>
    private void MarkUnreadOnRunEnd(string eventStreamId, EventEnvelope envelope, string? initiator)
    {
        if (initiator == TriggerKeys.InstanceMessage)
            return;

        if (envelope.Type == StructuralEventTypes.RunAborted && RunAbortReason(envelope) is null)
            return;

        _ = MarkUnreadAsync(eventStreamId);
    }

    /// <summary>Marks a stream unread on the server.</summary>
    /// <remarks>Fire-and-forget: the run lifecycle does not wait on the write. A failure is logged and the flag stays as it was.</remarks>
    /// <param name="eventStreamId">Id of the stream to mark unread.</param>
    private async Task MarkUnreadAsync(string eventStreamId)
    {
        try
        {
            await _entityService.SetStreamUnreadAsync(eventStreamId, true, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to mark stream {EventStreamId} unread after its run ended; the roster may not show the unread dot", eventStreamId);
        }
    }

    /// <summary>Reads the abort reason from a RunAborted envelope.</summary>
    /// <remarks>The envelope reaches subscribers with its payload as a JsonElement, so the reason is read structurally.</remarks>
    /// <param name="envelope">The terminal envelope to read.</param>
    /// <returns>The reason, or null when the abort carried none - a user-initiated stop.</returns>
    private static string? RunAbortReason(EventEnvelope envelope)
    {
        if (envelope.Data is not JsonElement data || data.ValueKind != JsonValueKind.Object)
            return null;

        if (!data.TryGetProperty("reason", out JsonElement reason))
            return null;

        return reason.ValueKind == JsonValueKind.String ? reason.GetString() : null;
    }

    private static bool IsTerminal(string eventType) =>
        eventType is StructuralEventTypes.RunCompleted or StructuralEventTypes.RunAborted;

    /// <summary>Maps an event type to the run status it reports.</summary>
    /// <param name="eventType">The event type name.</param>
    /// <returns>The run status, or null when the event type is unrelated to the run lifecycle.</returns>
    private static string? RunStatusOf(string eventType) =>
        eventType switch
        {
            StructuralEventTypes.RunStarted => "Running",
            StructuralEventTypes.RunCompleted => "Completed",
            StructuralEventTypes.RunAborted => "Aborted",
            _ => null,
        };

    /// <summary>Reads a stream's runtime and the archetype it was built from.</summary>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <param name="streamRuntime">The stream's runtime and archetype, or null when the stream has no runtime.</param>
    /// <returns>True when the stream has a runtime; false otherwise.</returns>
    private bool TryGetStreamRuntime(string eventStreamId, [NotNullWhen(true)] out StreamRuntime? streamRuntime)
        => _runtimes.TryGetValue(eventStreamId, out streamRuntime);
}
