using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Projections;
using Spondere.Client.Config;
using Spondere.Core.Entities;
using Spondere.Core.Graphs;

namespace Spondere.Client.Engine.Validation;

/// <summary>Checks an archetype's control trigger bindings against its graph and its declared projections.</summary>
/// <remarks>
/// A binding names a control, a projection that declares it, and the trigger node it fires. The checks follow
/// that chain: the control id must resolve to exactly one declared projection, the node must exist and accept
/// a trigger invocation, and the node must output the payload type the control produces. The bindings are then
/// checked as a set, because two controls of one projection bound to the same node cannot be told apart.
/// </remarks>
internal static class ControlBindingChecks
{
    /// <summary>Checks every control trigger binding against the graph and the declared projections.</summary>
    /// <remarks>
    /// Each binding is checked for a control id a declared projection actually declares, for a trigger node that
    /// exists in the graph and accepts a trigger invocation, and for a payload type the bound node's output ports
    /// carry. The bindings are then checked as a set for a node bound twice within one projection.
    /// A binding whose control id does not resolve to exactly one declared projection cannot be placed, so its
    /// node-level checks are skipped: the resolution is the defect the author acts on.
    /// </remarks>
    /// <param name="controlTriggerBindings">The archetype's control trigger bindings, or null when it binds none.</param>
    /// <param name="projections">Projection ids the archetype declares, or null when it declares none.</param>
    /// <param name="controlsByProjectionId">Control descriptors keyed by projection id, or null when the caller has no registry.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="labelsByNodeId">The display label per node id, so an issue names a node the way the canvas shows it.</param>
    /// <returns>One issue per defect found. Empty when every binding holds.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckControlBindings(
        ControlTriggerBindings? controlTriggerBindings,
        IReadOnlyList<string>? projections,
        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>>? controlsByProjectionId,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        IReadOnlyDictionary<string, string> labelsByNodeId)
    {
        List<ValidationIssue> issues = [];

        if (controlTriggerBindings is null || controlsByProjectionId is null)
            return issues;

        List<(ControlTriggerBinding Binding, string ProjectionId, ProjectionControlDescriptor Descriptor)> placed = [];

        foreach (ControlTriggerBinding binding in controlTriggerBindings.Bindings)
        {
            IReadOnlyList<(string ProjectionId, ProjectionControlDescriptor Descriptor)> declaring =
                ConfigSurfaceExtractor.ResolveDeclaringDescriptors(
                    binding.ControlId, projections, controlsByProjectionId);

            ValidationIssue? referentIssue = CheckControlBindingControlId(binding, declaring);
            if (referentIssue is not null)
            {
                issues.Add(referentIssue);
                continue;
            }

            (string projectionId, ProjectionControlDescriptor descriptor) = declaring[0];
            placed.Add((binding, projectionId, descriptor));

            nodeDescriptorsByNodeId.TryGetValue(binding.TriggerNodeId, out NodeDescriptor? triggerDescriptor);

            ValidationIssue? nodeIssue = CheckControlBindingNodeId(binding, triggerDescriptor, labelsByNodeId);
            if (nodeIssue is not null)
            {
                issues.Add(nodeIssue);
                continue;
            }

            ValidationIssue? payloadIssue = CheckControlBindingPayloadType(binding, descriptor, triggerDescriptor!, labelsByNodeId);
            if (payloadIssue is not null)
                issues.Add(payloadIssue);
        }

        issues.AddRange(CheckControlBindingNodeUnique(placed, labelsByNodeId));

        return issues;
    }

    /// <summary>Checks that a binding's control id names a control on exactly one declared projection.</summary>
    /// <param name="binding">The binding to check.</param>
    /// <param name="declaring">Every declared projection whose definition declares the binding's control id.</param>
    /// <returns>An issue when the control id resolves to no projection or to more than one, or null when it resolves to exactly one.</returns>
    private static ValidationIssue? CheckControlBindingControlId(
        ControlTriggerBinding binding,
        IReadOnlyList<(string ProjectionId, ProjectionControlDescriptor Descriptor)> declaring)
    {
        if (declaring.Count == 1)
            return null;

        if (declaring.Count == 0)
        {
            return new ValidationIssue(
                "control-binding-control-id",
                null,
                $"control '{binding.ControlId}' is not declared by any projection the archetype uses",
                "Declare the projection that carries the control, or bind a control the declared projections declare.");
        }

        string projectionIds = string.Join("', '", declaring.Select(d => d.ProjectionId));
        return new ValidationIssue(
            "control-binding-control-id",
            null,
            $"control '{binding.ControlId}' is declared by more than one projection: '{projectionIds}'",
            "Give each projection's controls distinct ids, so a binding names one control.");
    }

    /// <summary>Checks that a binding's trigger node exists in the graph and accepts a trigger invocation.</summary>
    /// <remarks>
    /// A node that exists but does not declare itself a trigger cannot be invoked: the engine delivers an external
    /// invocation only to a trigger node, so a binding to any other node would never fire.
    /// </remarks>
    /// <param name="binding">The binding to check.</param>
    /// <param name="triggerDescriptor">The bound node's descriptor, or null when the graph has no such node.</param>
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <returns>An issue naming the missing node or the non-trigger node, or null when the node can be invoked.</returns>
    private static ValidationIssue? CheckControlBindingNodeId(
        ControlTriggerBinding binding,
        NodeDescriptor? triggerDescriptor,
        IReadOnlyDictionary<string, string> labelsByNodeId)
    {
        if (triggerDescriptor is null)
        {
            return new ValidationIssue(
                "control-binding-node-exists",
                null,
                $"control '{binding.ControlId}' is bound to node '{NodeLabel.For(binding.TriggerNodeId, labelsByNodeId)}', which does not exist in the graph",
                "Bind the control to a trigger node in the graph, or add the node the binding names.");
        }

        if (!triggerDescriptor.IsTrigger)
        {
            return new ValidationIssue(
                "control-binding-node-exists",
                null,
                $"control '{binding.ControlId}' is bound to node '{NodeLabel.For(binding.TriggerNodeId, labelsByNodeId)}', which is not a trigger",
                "Bind the control to a trigger node, or replace the node with a trigger that takes the control's payload.");
        }

        return null;
    }

    /// <summary>Checks that the bound node can carry the payload type the control produces.</summary>
    /// <remarks>
    /// The control declares the graph type its payload carries, and the trigger node declares the graph type it
    /// emits on each output port. The check matches the two type names directly, the same way the edge type check
    /// matches port type names, so a trigger node built against any graph type is checkable without a mapping
    /// between CLR types and graph types: both sides already name graph types.
    /// The activation signal is not a payload. A trigger that emits only the activation signal carries no data, so
    /// a control with a payload cannot be bound to it.
    /// </remarks>
    /// <param name="binding">The binding to check.</param>
    /// <param name="controlDescriptor">The control's controlDescriptor.</param>
    /// <param name="triggerDescriptor">The bound trigger node's controlDescriptor.</param>
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <returns>An issue naming the payload type the node does not carry, or null when an output port carries it.</returns>
    private static ValidationIssue? CheckControlBindingPayloadType(
        ControlTriggerBinding binding,
        ProjectionControlDescriptor controlDescriptor,
        NodeDescriptor triggerDescriptor,
        IReadOnlyDictionary<string, string> labelsByNodeId)
    {
        bool carriesPayload = triggerDescriptor.OutputPorts
            .Any(port => port.TypeName == controlDescriptor.PayloadTypeName);

        if (carriesPayload)
            return null;

        string carriedTypes = string.Join("', '", triggerDescriptor.OutputPorts.Select(port => port.TypeName));
        return new ValidationIssue(
            "control-binding-payload-type",
            null,
            $"control '{binding.ControlId}' produces '{controlDescriptor.PayloadTypeName}', which node '{NodeLabel.For(binding.TriggerNodeId, labelsByNodeId)}' does not output (it outputs '{carriedTypes}')",
            "Bind the control to a trigger node whose output port carries the control's payload type.");
    }

    /// <summary>Checks that no two controls of one projection bind the same node.</summary>
    /// <remarks>
    /// A node receives one invocation per fire, so two controls of one projection bound to it would fire the same
    /// node for two different inputs with no way to tell them apart. The same node bound by two different
    /// projections is allowed: each projection fires its own run.
    /// </remarks>
    /// <param name="placed">The bindings whose control id resolved to exactly one declared projection.</param>
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <returns>One issue per binding that repeats a node already bound within its projection. Empty when every node is bound once per projection.</returns>
    private static IReadOnlyList<ValidationIssue> CheckControlBindingNodeUnique(
        IReadOnlyList<(ControlTriggerBinding Binding, string ProjectionId, ProjectionControlDescriptor Descriptor)> placed,
        IReadOnlyDictionary<string, string> labelsByNodeId)
    {
        List<ValidationIssue> issues = [];

        foreach (IGrouping<string, (ControlTriggerBinding Binding, string ProjectionId, ProjectionControlDescriptor Descriptor)> byProjection
                 in placed.GroupBy(entry => entry.ProjectionId))
        {
            foreach (IGrouping<string, (ControlTriggerBinding Binding, string ProjectionId, ProjectionControlDescriptor Descriptor)> byNode
                     in byProjection.GroupBy(entry => entry.Binding.TriggerNodeId))
            {
                if (byNode.Count() < 2)
                    continue;

                string controlIds = string.Join("', '", byNode.Select(entry => entry.Binding.ControlId));
                issues.Add(new ValidationIssue(
                    "control-binding-node-unique",
                    null,
                    $"node '{NodeLabel.For(byNode.Key, labelsByNodeId)}' is bound more than once in projection '{byProjection.Key}' by controls '{controlIds}'",
                    "Bind each control to its own trigger node within a projection."));
            }
        }

        return issues;
    }
}
