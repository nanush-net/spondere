using Spondere.Abstractions.Projections;
using Spondere.Core.Entities;
using Spondere.Core.Graphs;
using Spondere.Nodes;
using Spondere.Nodes.Triggers;

namespace Spondere.Client.Services.Projections;

public sealed partial class ProjectionService // Controls
{
    /// <summary>The control kind each trigger node type is fired from.</summary>
    /// <remarks>
    /// The map is the one place a trigger node type meets the control vocabulary. A trigger node knows no control
    /// kind, and a trigger type absent from the map keeps the kind its control declares.
    /// </remarks>
    private static readonly IReadOnlyDictionary<string, string> ControlKindByTriggerNodeType =
        new Dictionary<string, string>
        {
            [nameof(StringTriggerNode)] = ControlKinds.TextInput,
            [nameof(CompoundTriggerNode)] = ControlKinds.MultimodalInput
        };

    /// <summary>Gets the projection input controls a stream's viewport renders.</summary>
    /// <remarks>
    /// The kind decides which component the browser renders and which hub method the control fires. A control's
    /// kind is resolved from the trigger node the archetype binds it to, so a control bound to a trigger that
    /// accepts attachments renders as the compound control. A control with no binding, or a binding to a trigger
    /// type the map does not name, keeps the kind its projection declares.
    /// The returned descriptors are copies: the registry's declarations are unchanged.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The controls of every projection the stream declares, in declared order. Empty when the stream declares none or its archetype cannot be read. Never null.</returns>
    public async Task<IReadOnlyList<ProjectionControlDescriptor>> GetControlsAsync(
        string eventStreamId,
        CancellationToken cancellationToken)
    {
        Archetype? archetype = await ResolveArchetypeAsync(eventStreamId, cancellationToken);
        if (archetype?.Projections is not { Count: > 0 } projectionIds)
            return [];

        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>> controlsByProjectionId =
            _definitionRegistry.GetControlsByProjectionId();

        List<ProjectionControlDescriptor> controls = [];
        foreach (string projectionId in projectionIds)
        {
            if (!controlsByProjectionId.TryGetValue(projectionId, out IReadOnlyList<ProjectionControlDescriptor>? projectionControls))
            {
                _logger.LogWarning(
                    "Stream {EventStreamId} declares unregistered projection {ProjectionId}",
                    eventStreamId, projectionId);
                continue;
            }

            foreach (ProjectionControlDescriptor control in projectionControls)
                controls.Add(control with { Kind = ResolveControlKind(archetype, control) });
        }

        return controls;
    }

    /// <summary>Resolves the kind a stream renders a control as.</summary>
    /// <param name="archetype">The archetype whose bindings and trigger nodes decide the kind.</param>
    /// <param name="control">The control whose declared kind is the fallback.</param>
    /// <returns>The control kind of the bound trigger node's type, or the control's declared kind when the control is unbound or its trigger type carries no kind.</returns>
    private static string ResolveControlKind(Archetype archetype, ProjectionControlDescriptor control)
    {
        string? triggerNodeType = ResolveBoundTriggerNodeType(archetype, control.Id);
        if (triggerNodeType is null)
            return control.Kind;

        return ControlKindByTriggerNodeType.GetValueOrDefault(triggerNodeType, control.Kind);
    }

    /// <summary>Resolves the type of the trigger node a control is bound to.</summary>
    /// <param name="archetype">The archetype whose bindings and graph are read.</param>
    /// <param name="controlId">Id of the projection input control.</param>
    /// <returns>The bound node's type name, or null when the control is unbound or the binding names no node in the graph.</returns>
    private static string? ResolveBoundTriggerNodeType(Archetype archetype, string controlId)
    {
        ControlTriggerBinding? binding = null;
        foreach (ControlTriggerBinding candidate in archetype.ControlTriggerBindings?.Bindings ?? [])
        {
            if (candidate.ControlId != controlId)
                continue;

            binding = candidate;
            break;
        }

        if (binding is null)
            return null;

        foreach (GraphNode node in archetype.Graph.Nodes)
        {
            if (node.NodeId == binding.TriggerNodeId)
                return node.NodeType;
        }

        return null;
    }
}
