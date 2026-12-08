using Spondere.Client.Config;
using Spondere.Client.Engine.Runtime;
using Spondere.Client.Engine.Validation;
using Spondere.Core.Entities;
using Spondere.Core.Events;

namespace Spondere.Client.Services.Runs;

public sealed partial class RunService // Build
{
    /// <summary>Builds and starts a stream's runtime from its archetype.</summary>
    /// <remarks>Runs inside the stream's runtime guard, so the caller owns the mutual exclusion.</remarks>
    /// <param name="eventStreamId">Id of the stream to build the runtime for.</param>
    /// <param name="cancellationToken">Cancels the reads and the resolution.</param>
    /// <returns>An ensure result carrying the built runtime and its archetype, or a failure carrying the reason. Never null.</returns>
    private async Task<RuntimeProvisionReport> BuildRuntimeAsync(
        string eventStreamId,
        CancellationToken cancellationToken)
    {
        EventStream? stream = await _entityService.GetEventStreamAsync(eventStreamId, cancellationToken);
        if (stream?.InstanceRef is null)
            return RuntimeProvisionReport.Failed(FailWithLog(LogLevel.Error, $"Stream {eventStreamId} has no instance"));

        Instance? instance = await _entityService.GetInstanceAsync(stream.InstanceRef, cancellationToken);
        if (instance is null)
            return RuntimeProvisionReport.Failed(FailWithLog(LogLevel.Error, $"Instance {stream.InstanceRef} not found"));

        Archetype? archetype = await _entityService.GetArchetypeAsync(instance.ArchetypeRef, cancellationToken);
        if (archetype is null)
            return RuntimeProvisionReport.Failed(FailWithLog(LogLevel.Error, $"Archetype {instance.ArchetypeRef} not found"));

        ValidationResult hashResult = GraphValidator.VerifyGraphHash(
            archetype, _nodeRegistry, _graphTypeRegistry, _projectionDefinitionRegistry.GetControlsByProjectionId());

        if (hashResult.Graph is null)
        {
            string detail = hashResult.Report is { } report && report.Issues.Count > 0
                ? string.Join("; ", report.Issues.Take(5).Select(issue => $"{issue.Check}: {issue.Problem} ({issue.Resolution})"))
                : "the graph failed validation after its hash changed";
            return RuntimeProvisionReport.Failed(FailWithLog(
                LogLevel.Error, $"Graph hash verification failed for archetype: {archetype.Name} | id: {archetype.Id}: {detail}"));
        }

        IValidatedGraph validatedGraph = hashResult.Graph;

        StreamConfigValuesResult valuesResult = await ResolveStreamConfigValuesAsync(
            eventStreamId, archetype, instance, LogLevel.Error, cancellationToken);
        if (!valuesResult.IsResolved)
            return RuntimeProvisionReport.Failed(valuesResult.Error!);

        IEventBus bus = _busRegistry.GetOrCreate(eventStreamId);

        GraphRuntime runtime = _graphRuntimeFactory.Create(
            bus, validatedGraph, valuesResult.ConfigValues!, eventStreamId);

        IDisposable runStatusSubscription = bus.Subscribe(RaiseRunStateChanged);
        IDisposable configSubscription = bus.Subscribe(OnStreamConfigChanged);

        Action<Instance> instanceConfigSubscription = CreateInstanceConfigSubscription(eventStreamId, instance.Id);
        _entityService.OnInstanceUpdated += instanceConfigSubscription;

        StreamRuntime streamRuntime = new(
            eventStreamId, runtime, archetype, runStatusSubscription, configSubscription, instanceConfigSubscription);
        _runtimes[eventStreamId] = streamRuntime;

        try
        {
            await SeedVariableDefaultsAsync(eventStreamId, validatedGraph, bus, cancellationToken);

            (IReadOnlySet<string> preRunCompletedNodeIds, IReadOnlySet<string> preRunAbortedNodeIds) =
                BindTriggerNodes(streamRuntime, valuesResult);
            runtime.RegisterPreTerminalTriggerNodeIds(preRunCompletedNodeIds, preRunAbortedNodeIds);
        }
        catch
        {
            TeardownRuntime(eventStreamId, streamRuntime);
            throw;
        }

        _logger.LogInformation("Runtime started for stream {EventStreamId}", eventStreamId);
        ClearStaleRuntime(eventStreamId);
        RuntimeStateChanged?.Invoke(eventStreamId, true);

        return RuntimeProvisionReport.Exists;
    }

    private Action<Instance> CreateInstanceConfigSubscription(string eventStreamId, string instanceId)
    {
        return changed =>
        {
            if (changed.Id != instanceId) return;

            _ = RunGuardedAsync(
                eventStreamId,
                "Re-resolving config for stream {EventStreamId} after instance update failed",
                () => ReResolveConfigValuesAsync(eventStreamId));
        };
    }
}
