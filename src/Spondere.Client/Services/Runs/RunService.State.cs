using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Infrastructure;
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

    /// <summary>Aborts the stream's stuck run, if its recorded events show one.</summary>
    /// <remarks>
    /// A stuck run is one whose <c>RunStarted</c> event has no matching <c>RunCompleted</c> or
    /// <c>RunAborted</c> later in the stream. When none exists the stream is genuinely idle and nothing is
    /// appended.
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

        _streamStatuses[eventStreamId] = "Aborted";
        RunStateChanged?.Invoke(eventStreamId, "Aborted");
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

        if (envelope.RunId is { } runId && IsTerminal(envelope.Type))
            _gate.CleanupRun(runId);

        _streamStatuses[eventStreamId] = status;
        RunStateChanged?.Invoke(eventStreamId, status);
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
