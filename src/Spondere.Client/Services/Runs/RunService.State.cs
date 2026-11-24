using System.Diagnostics.CodeAnalysis;
using Spondere.Abstractions.Events;

namespace Spondere.Client.Services.Runs;

public sealed partial class RunService // State
{
    /// <summary>Stops a stream's run.</summary>
    /// <remarks>Does nothing when the stream has no runtime.</remarks>
    /// <param name="eventStreamId">Id of the stream to stop.</param>
    /// <param name="reason">Reason for the stop, or null.</param>
    public void StopRun(string eventStreamId, string? reason = null)
    {
        if (!_runtimes.TryGetValue(eventStreamId, out StreamRuntime? streamRuntime))
            return;

        streamRuntime.Runtime.RequestStopRun(reason);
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
