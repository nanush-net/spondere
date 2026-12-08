using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Projections;
using Spondere.Abstractions.Types.Resources;
using Spondere.Client.Config;
using Spondere.Client.Engine.Runtime;
using Spondere.Core.Entities;
using Spondere.Core.Graphs;
using Spondere.Nodes;
using Spondere.Nodes.Triggers;

namespace Spondere.Client.Services.Runs;

public sealed partial class RunService // Triggers
{
    /// <summary>Fires a projection input control into the trigger node the archetype binds it to.</summary>
    /// <remarks>
    /// The UI sends a control id and a payload; it never names a trigger node. The archetype's control
    /// trigger bindings resolve the control to the node, and the runtime invokes that node with the payload.
    /// The binding is read outside the graph hash, so a binding left pointing at a removed node passes the hash
    /// check and fails here instead: the runtime's node lookup throws, and the failure is reported as a failed
    /// fire rather than escaping. That is an expected outcome - the binding was valid when it was saved and the
    /// graph changed since.
    /// The payload is passed through untouched. Parsing it belongs to the trigger node.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream to fire on.</param>
    /// <param name="controlId">Id of the projection input control that fired.</param>
    /// <param name="payload">Payload for the trigger node, or null.</param>
    /// <param name="cancellationToken">Cancels the runtime ensure.</param>
    /// <returns>The fire result. Never null.</returns>
    public async Task<FireControlReport> FireControlAsync(
        string eventStreamId,
        string controlId,
        object? payload,
        CancellationToken cancellationToken)
    {
        RuntimeProvisionReport built = await CreateRuntimeAsync(eventStreamId, cancellationToken);
        if (built.ProvisionStatus == RuntimeProvisionStatus.Failed)
            return FireControlReport.RuntimeCreationFailed(controlId, built.Error!);

        if (!TryGetStreamRuntime(eventStreamId, out StreamRuntime? streamRuntime))
            return FireControlReport.RuntimeCreationFailed(controlId, FailWithLog(
                LogLevel.Error, $"Stream {eventStreamId} lost its runtime between the ensure and the fire"));

        string? triggerNodeId = ResolveTriggerNodeId(streamRuntime.Archetype, controlId);
        if (triggerNodeId is null)
            return FireControlReport.NoBinding(controlId, FailWithLog(
                LogLevel.Warning, $"Control {controlId} on stream {eventStreamId} is bound to no trigger node"));

        string? triggerKey = ResolveTriggerKey(streamRuntime.Archetype, controlId);

        try
        {
            streamRuntime.Runtime.InvokeTriggerNode(triggerNodeId, payload, triggerKey);
        }
        catch (KeyNotFoundException)
        {
            return FireControlReport.Failed(controlId, FailWithLog(
                LogLevel.Error,
                $"Control {controlId} on stream {eventStreamId} is bound to node {triggerNodeId}, which is not in the graph"));
        }

        return FireControlReport.Fired(controlId);
    }

    /// <summary>Invokes a trigger node on a stream, building the runtime when missing.</summary>
    /// <remarks>Unlike <see cref="FireControlAsync"/>, the caller names the node; the archetype's control bindings are not consulted.</remarks>
    /// <param name="eventStreamId">Id of the stream to invoke on.</param>
    /// <param name="triggerNodeId">Id of the trigger node to invoke.</param>
    /// <param name="payload">Payload for the trigger, or null.</param>
    /// <param name="cancellationToken">Cancels the runtime ensure.</param>
    /// <param name="triggerKey">Semantic key of the trigger activation, or null for an unkeyed firing.</param>
    /// <returns>Invoked when the payload reached the node; Failed with the reason otherwise. Never null.</returns>
    public async Task<TriggerInvokeReport> InvokeTriggerNodeAsync(
        string eventStreamId,
        string triggerNodeId,
        object? payload,
        CancellationToken cancellationToken,
        string? triggerKey = null)
    {
        RuntimeProvisionReport built = await CreateRuntimeAsync(eventStreamId, cancellationToken);
        if (built.ProvisionStatus == RuntimeProvisionStatus.Failed)
            return TriggerInvokeReport.Failed(built.Error!);

        if (!TryGetStreamRuntime(eventStreamId, out StreamRuntime? streamRuntime))
            return TriggerInvokeReport.Failed(FailWithLog(
                LogLevel.Error, $"Stream {eventStreamId} lost its runtime between the ensure and the invoke"));

        try
        {
            streamRuntime.Runtime.InvokeTriggerNode(triggerNodeId, payload, triggerKey);
        }
        catch (KeyNotFoundException)
        {
            return TriggerInvokeReport.Failed(FailWithLog(
                LogLevel.Error, $"Stream {eventStreamId} has no node {triggerNodeId}"));
        }

        return TriggerInvokeReport.Invoked;
    }

    /// <summary>Binds every trigger node of a graph to the trigger definition its config names.</summary>
    /// <remarks>
    /// A trigger node declares <c>IsTrigger</c> on its descriptor and names its trigger definition in a
    /// <c>binding</c> value field. The resolved config values carry that reference pool-validated and typed, so the
    /// binding resolves from them rather than from the profile's raw value.
    /// A trigger node has one binding. A node a projection input control fires is reached through the
    /// archetype's control trigger bindings, which name the node directly, so it is not also registered with the
    /// trigger router: the control owns it, and a second route would fire the same node from two places.
    /// A trigger node with neither binding is left unbound: nothing fires it, and the graph cannot be invoked
    /// through that node.
    /// Nodes typed <see cref="PreRunCompletedTriggerNode"/> or <see cref="PreRunAbortedTriggerNode"/> are skipped by
    /// the binding loop and collected instead: they are auto-bound to their system event by type, not to a
    /// trigger definition.
    /// </remarks>
    /// <param name="streamRuntime">The stream's runtime record: the stream id, the runtime that owns the graph's nodes, and the archetype whose graph is bound.</param>
    /// <param name="streamConfigValuesResult">The stream's resolved config values, and the ids of the nodes a projection input control fires.</param>
    /// <returns>The ids of the pre-terminal trigger nodes, split by the terminal kind they fire before. Empty sets when the graph has none.</returns>
    private (IReadOnlySet<string> Completed, IReadOnlySet<string> Aborted) BindTriggerNodes(
        StreamRuntime streamRuntime,
        StreamConfigValuesResult streamConfigValuesResult)
    {
        string eventStreamId = streamRuntime.EventStreamId;
        GraphRuntime runtime = streamRuntime.Runtime;
        ArchetypeGraph graph = streamRuntime.Archetype.Graph;
        ConfigValues configValues = streamConfigValuesResult.ConfigValues!;
        IReadOnlySet<string> controlBoundNodeIds = streamConfigValuesResult.ControlBoundNodeIds;
        HashSet<string> preRunCompletedNodeIds = [];
        HashSet<string> preRunAbortedNodeIds = [];

        foreach (GraphNode node in graph.Nodes)
        {
            NodeDescriptor? descriptor = _nodeRegistry.ResolveDescriptor(node.NodeType);
            if (descriptor is null || !descriptor.IsTrigger)
                continue;

            if (node.NodeType == nameof(PreRunCompletedTriggerNode))
            {
                preRunCompletedNodeIds.Add(node.NodeId);
                continue;
            }

            if (node.NodeType == nameof(PreRunAbortedTriggerNode))
            {
                preRunAbortedNodeIds.Add(node.NodeId);
                continue;
            }

            if (controlBoundNodeIds.Contains(node.NodeId))
                continue;

            string bindingKey = $"{node.NodeId}.{TriggerNode.Binding.Name}";
            if (!configValues.Values.TryGetValue(bindingKey, out object? resolvedValue)
                || resolvedValue is not TriggerRef triggerDefinitionRef
                || string.IsNullOrEmpty(triggerDefinitionRef.PoolEntryId))
            {
                _logger.LogWarning(
                    "Trigger node {NodeId} has no trigger definition binding; nothing will fire it",
                    node.NodeId);
                continue;
            }

            _triggerRouter.Bind(
                triggerDefinitionRef.PoolEntryId,
                eventStreamId,
                runtime,
                node.NodeId);
        }

        return (preRunCompletedNodeIds, preRunAbortedNodeIds);
    }

    /// <summary>Resolves the trigger node a control is bound to.</summary>
    /// <param name="archetype">The archetype whose bindings are read.</param>
    /// <param name="controlId">Id of the projection input control.</param>
    /// <returns>The bound trigger node id, or null when the archetype binds the control to no node.</returns>
    private static string? ResolveTriggerNodeId(Archetype archetype, string controlId)
    {
        IReadOnlyList<ControlTriggerBinding>? bindings = archetype.ControlTriggerBindings?.Bindings;
        if (bindings is null)
            return null;

        foreach (ControlTriggerBinding binding in bindings)
        {
            if (binding.ControlId == controlId)
                return binding.TriggerNodeId;
        }

        return null;
    }

    /// <summary>Resolves the trigger key a control carries.</summary>
    /// <remarks>
    /// Reads the control's <c>TriggerKey</c> from the projection descriptor, defaulting to the control's Id
    /// when no key is set.
    /// </remarks>
    /// <param name="archetype">The archetype whose projections are read.</param>
    /// <param name="controlId">Id of the projection input control.</param>
    /// <returns>The trigger key, or null when the control is not found on any declared projection.</returns>
    private string? ResolveTriggerKey(Archetype archetype, string controlId)
    {
        if (archetype.Projections is null || archetype.Projections.Count == 0)
            return null;

        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>> controlsByProjectionId =
            _projectionDefinitionRegistry.GetControlsByProjectionId();

        foreach (string projectionId in archetype.Projections)
        {
            if (!controlsByProjectionId.TryGetValue(projectionId, out IReadOnlyList<ProjectionControlDescriptor>? controls))
                continue;

            foreach (ProjectionControlDescriptor control in controls)
            {
                if (control.Id == controlId)
                    return control.TriggerKey ?? control.Id;
            }
        }

        return null;
    }
}
