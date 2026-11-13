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
    /// <summary>Checks every binding's control id against the declared projections.</summary>
    /// <param name="controlTriggerBindings">The archetype's control trigger bindings, or null when it binds none.</param>
    /// <param name="projections">Projection ids the archetype declares, or null when it declares none.</param>
    /// <param name="controlsByProjectionId">Control descriptors keyed by projection id, or null when the caller has no registry.</param>
    /// <returns>One issue per binding whose control id does not resolve to exactly one declared projection. Empty when every control id resolves.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckControlBindingControlIdUnique(
        ControlTriggerBindings? controlTriggerBindings,
        IReadOnlyList<string>? projections,
        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>>? controlsByProjectionId)
    {
        List<ValidationIssue> issues = [];

        if (controlTriggerBindings is null || controlsByProjectionId is null)
            return issues;

        foreach (ControlTriggerBinding binding in controlTriggerBindings.Bindings)
        {
            IReadOnlyList<(string ProjectionId, ProjectionControlDescriptor Descriptor)> declaring =
                ConfigSurfaceExtractor.GetDeclaredProjectionControls(binding.ControlId, projections, controlsByProjectionId);

            ValidationIssue? issue = CheckControlBindingControlIdUnique(binding, declaring);
            if (issue is not null)
                issues.Add(issue);
        }

        return issues;
    }

    /// <summary>Checks every binding's trigger node against the graph.</summary>
    /// <remarks>
    /// A binding whose control id does not resolve to exactly one declared projection cannot be placed, so its
    /// node-level checks are skipped: the resolution is the defect the author acts on.
    /// </remarks>
    /// <param name="controlTriggerBindings">The archetype's control trigger bindings, or null when it binds none.</param>
    /// <param name="projections">Projection ids the archetype declares, or null when it declares none.</param>
    /// <param name="controlsByProjectionId">Control descriptors keyed by projection id, or null when the caller has no registry.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <returns>One issue per binding whose trigger node is missing or does not accept a trigger invocation. Empty when every trigger node holds.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckControlBindingNodeExists(
        ControlTriggerBindings? controlTriggerBindings,
        IReadOnlyList<string>? projections,
        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>>? controlsByProjectionId,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        IReadOnlyDictionary<string, string> labelsByNodeId)
    {
        List<ValidationIssue> issues = [];

        if (controlTriggerBindings is null || controlsByProjectionId is null)
            return issues;

        foreach (ControlTriggerBinding binding in controlTriggerBindings.Bindings)
        {
            IReadOnlyList<(string ProjectionId, ProjectionControlDescriptor Descriptor)> declaring =
                ConfigSurfaceExtractor.GetDeclaredProjectionControls(binding.ControlId, projections, controlsByProjectionId);

            if (CheckControlBindingControlIdUnique(binding, declaring) is not null)
                continue;

            nodeDescriptorsByNodeId.TryGetValue(binding.TriggerNodeId, out NodeDescriptor? triggerDescriptor);

            ValidationIssue? issue = CheckControlBindingNodeExists(binding, triggerDescriptor, labelsByNodeId);
            if (issue is not null)
                issues.Add(issue);
        }

        return issues;
    }

    /// <summary>Checks every binding's payload type against the trigger node's output ports.</summary>
    /// <remarks>
    /// A binding whose control id does not resolve, or whose trigger node is missing or not a trigger, belongs to
    /// the check that owns that level, so it is skipped here.
    /// </remarks>
    /// <param name="controlTriggerBindings">The archetype's control trigger bindings, or null when it binds none.</param>
    /// <param name="projections">Projection ids the archetype declares, or null when it declares none.</param>
    /// <param name="controlsByProjectionId">Control descriptors keyed by projection id, or null when the caller has no registry.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <returns>One issue per binding whose trigger node does not output the control's payload type. Empty when every payload type is carried.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckControlBindingPayloadType(
        ControlTriggerBindings? controlTriggerBindings,
        IReadOnlyList<string>? projections,
        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>>? controlsByProjectionId,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        IReadOnlyDictionary<string, string> labelsByNodeId)
    {
        List<ValidationIssue> issues = [];

        if (controlTriggerBindings is null || controlsByProjectionId is null)
            return issues;

        foreach (ControlTriggerBinding binding in controlTriggerBindings.Bindings)
        {
            IReadOnlyList<(string ProjectionId, ProjectionControlDescriptor Descriptor)> declaring =
                ConfigSurfaceExtractor.GetDeclaredProjectionControls(binding.ControlId, projections, controlsByProjectionId);

            if (CheckControlBindingControlIdUnique(binding, declaring) is not null)
                continue;

            nodeDescriptorsByNodeId.TryGetValue(binding.TriggerNodeId, out NodeDescriptor? triggerDescriptor);

            if (CheckControlBindingNodeExists(binding, triggerDescriptor, labelsByNodeId) is not null)
                continue;

            ValidationIssue? issue = CheckControlBindingPayloadType(
                binding, declaring[0].Descriptor, triggerDescriptor!, labelsByNodeId);
            if (issue is not null)
                issues.Add(issue);
        }

        return issues;
    }

    /// <summary>Checks that no two controls of one projection bind the same node.</summary>
    /// <remarks>
    /// The check runs over the bindings whose control id resolved to exactly one declared projection. A binding
    /// that does not resolve belongs to the control id check, so it takes no part here.
    /// </remarks>
    /// <param name="controlTriggerBindings">The archetype's control trigger bindings, or null when it binds none.</param>
    /// <param name="projections">Projection ids the archetype declares, or null when it declares none.</param>
    /// <param name="controlsByProjectionId">Control descriptors keyed by projection id, or null when the caller has no registry.</param>
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <returns>One issue per node bound more than once within one projection. Empty when every node is bound once per projection.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckControlBindingNodeUnique(
        ControlTriggerBindings? controlTriggerBindings,
        IReadOnlyList<string>? projections,
        IReadOnlyDictionary<string, IReadOnlyList<ProjectionControlDescriptor>>? controlsByProjectionId,
        IReadOnlyDictionary<string, string> labelsByNodeId)
    {
        if (controlTriggerBindings is null || controlsByProjectionId is null)
            return [];

        List<(ControlTriggerBinding Binding, string ProjectionId, ProjectionControlDescriptor Descriptor)> resolvedBindings = [];

        foreach (ControlTriggerBinding binding in controlTriggerBindings.Bindings)
        {
            IReadOnlyList<(string ProjectionId, ProjectionControlDescriptor Descriptor)> declaring =
                ConfigSurfaceExtractor.GetDeclaredProjectionControls(binding.ControlId, projections, controlsByProjectionId);

            if (CheckControlBindingControlIdUnique(binding, declaring) is not null)
                continue;

            resolvedBindings.Add((binding, declaring[0].ProjectionId, declaring[0].Descriptor));
        }

        return CheckControlBindingNodeUnique(resolvedBindings, labelsByNodeId);
    }

    /// <summary>Checks that a binding's control id names a control on exactly one declared projection.</summary>
    /// <param name="binding">The binding to check.</param>
    /// <param name="declaring">Every declared projection whose definition declares the binding's control id.</param>
    /// <returns>An issue when the control id resolves to no projection or to more than one, or null when it resolves to exactly one.</returns>
    private static ValidationIssue? CheckControlBindingControlIdUnique(
        ControlTriggerBinding binding,
        IReadOnlyList<(string ProjectionId, ProjectionControlDescriptor Descriptor)> declaring)
    {
        if (declaring.Count == 1)
            return null;

        if (declaring.Count == 0)
        {
            return new ValidationIssue(
                CheckNames.ControlBindingControlIdUnique,
                null,
                $"control '{binding.ControlId}' is not declared by any projection the archetype uses",
                "Declare the projection that carries the control, or bind a control the declared projections declare.");
        }

        string projectionIds = string.Join("', '", declaring.Select(d => d.ProjectionId));
        return new ValidationIssue(
            CheckNames.ControlBindingControlIdUnique,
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
    private static ValidationIssue? CheckControlBindingNodeExists(
        ControlTriggerBinding binding,
        NodeDescriptor? triggerDescriptor,
        IReadOnlyDictionary<string, string> labelsByNodeId)
    {
        if (triggerDescriptor is null)
        {
            return new ValidationIssue(
                CheckNames.ControlBindingNodeExists,
                null,
                $"control '{binding.ControlId}' is bound to node '{NodeLabel.For(binding.TriggerNodeId, labelsByNodeId)}', which does not exist in the graph",
                "Bind the control to a trigger node in the graph, or add the node the binding names.");
        }

        if (!triggerDescriptor.IsTrigger)
        {
            return new ValidationIssue(
                CheckNames.ControlBindingNodeExists,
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
    /// <param name="controlDescriptor">The control's descriptor.</param>
    /// <param name="triggerDescriptor">The bound trigger node's descriptor.</param>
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
            CheckNames.ControlBindingPayloadType,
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
    /// <param name="resolvedBindings">The bindings whose control id resolved to exactly one declared projection, with that projection and its control descriptor.</param>
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <returns>One issue per binding that repeats a node already bound within its projection. Empty when every node is bound once per projection.</returns>
    private static IReadOnlyList<ValidationIssue> CheckControlBindingNodeUnique(
        IReadOnlyList<(ControlTriggerBinding Binding, string ProjectionId, ProjectionControlDescriptor Descriptor)> resolvedBindings,
        IReadOnlyDictionary<string, string> labelsByNodeId)
    {
        List<ValidationIssue> issues = [];

        foreach (IGrouping<string, (ControlTriggerBinding Binding, string ProjectionId, ProjectionControlDescriptor Descriptor)> byProjection
                 in resolvedBindings.GroupBy(entry => entry.ProjectionId))
        {
            foreach (IGrouping<string, (ControlTriggerBinding Binding, string ProjectionId, ProjectionControlDescriptor Descriptor)> byNode
                     in byProjection.GroupBy(entry => entry.Binding.TriggerNodeId))
            {
                if (byNode.Count() < 2)
                    continue;

                string controlIds = string.Join("', '", byNode.Select(entry => entry.Binding.ControlId));
                issues.Add(new ValidationIssue(
                    CheckNames.ControlBindingNodeUnique,
                    null,
                    $"node '{NodeLabel.For(byNode.Key, labelsByNodeId)}' is bound more than once in projection '{byProjection.Key}' by controls '{controlIds}'",
                    "Bind each control to its own trigger node within a projection."));
            }
        }

        return issues;
    }
}
