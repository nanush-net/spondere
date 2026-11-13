using Spondere.Abstractions.Events;
using Spondere.Client.Config;
using Spondere.Core.Entities;

namespace Spondere.Client.Services.Runs;

public sealed partial class RunService // Config
{
    /// <summary>Starts a config re-resolve for a stream whose tape recorded an override.</summary>
    /// <remarks>
    /// The bus notifies synchronously and its handler cannot await, so the re-resolve runs as its own task
    /// under the stream's guard. A fault therefore has no caller to reach: it is caught and logged by the
    /// guard helper, never surfaced through the append, whose caller is the user's own write.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream that changed.</param>
    /// <param name="envelope">The event the bus appended.</param>
    private void OnStreamConfigChanged(string eventStreamId, EventEnvelope envelope)
    {
        if (envelope.Type != StructuralEventTypes.ConfigChanged)
            return;

        _ = RunGuardedAsync(
            eventStreamId,
            "Re-resolving config for stream {EventStreamId} failed; the runtime keeps the config it holds",
            () => ReResolveConfigValuesAsync(eventStreamId));
    }

    /// <summary>Re-resolves a stream's effective config and pushes it to the live runtime.</summary>
    /// <remarks>
    /// Runs under the stream's runtime guard, which the caller holds, so a push cannot interleave with a build
    /// or a release. A stream with no runtime has nothing to push to, and the next build resolves the config
    /// from the tape anyway.
    /// The push is gated on the whole chain: an edit that validation or resolution rejects never reaches the
    /// runtime, which keeps the config it already holds. The trigger routes are re-bound from the pushed config,
    /// because a binding is config-shaped data.
    /// The report is the surface a notifier will read; the guard helper that runs this work discards it today.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream to re-resolve.</param>
    /// <returns>Absent when the stream has no runtime, Exists when the push landed, or Failed with the reason. Never null.</returns>
    private async Task<RuntimeProvisionReport> ReResolveConfigValuesAsync(string eventStreamId)
    {
        if (!TryGetStreamRuntime(eventStreamId, out StreamRuntime? streamRuntime))
        {
            _logger.LogInformation(
                "Stream {EventStreamId} recorded a config override with no runtime; the next build resolves it",
                eventStreamId);
            return RuntimeProvisionReport.Absent;
        }

        EventStream? stream = await _entityService.GetEventStreamAsync(eventStreamId, CancellationToken.None);
        if (stream?.InstanceRef is null)
            return RuntimeProvisionReport.Failed(FailWithLog(LogLevel.Warning, $"Stream {eventStreamId} has no instance"));

        Instance? instance = await _entityService.GetInstanceAsync(stream.InstanceRef, CancellationToken.None);
        if (instance is null)
            return RuntimeProvisionReport.Failed(FailWithLog(LogLevel.Warning, $"Instance {stream.InstanceRef} not found"));

        StreamConfigValuesResult valuesResult = await ResolveStreamConfigValuesAsync(
            eventStreamId, streamRuntime.Archetype, instance, LogLevel.Warning, CancellationToken.None);
        if (!valuesResult.IsResolved)
            return RuntimeProvisionReport.Failed(valuesResult.Error!);

        streamRuntime.Runtime.UpdateResolvedConfigValues(valuesResult.ConfigValues!);

        _triggerRouter.Unbind(eventStreamId);
        BindTriggerNodes(streamRuntime, valuesResult);

        _logger.LogInformation("Pushed resolved config values to runtime for stream {EventStreamId}", eventStreamId);
        return RuntimeProvisionReport.Exists;
    }

    private async Task<StreamConfigValuesResult> ResolveStreamConfigValuesAsync(
        string eventStreamId,
        Archetype archetype,
        Instance instance,
        LogLevel logLevel,
        CancellationToken cancellationToken)
    {
        StreamConfigValuesResult valuesResult = await _configService.ResolveStreamConfigValuesPipelineAsync(
            eventStreamId, archetype, instance, cancellationToken);

        if (valuesResult.IsResolved) return valuesResult;

        foreach (ConfigIssue issue in valuesResult.Issues)
        {
            _logger.Log(
                logLevel,
                "Config resolution failed for instance {InstanceId}: {IssueType} on {Key} - {Message}",
                instance.Id, issue.IssueType, issue.Key, issue.Message);
        }
        _logger.Log(logLevel, "Run inputs failed: {Error}", valuesResult.Error);

        return valuesResult;
    }
}
