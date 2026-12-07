using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Types.Resources;
using Spondere.Core.Graphs;

namespace Spondere.Client.Engine.Validation;

/// <summary>Checks an archetype's entry node against its graph.</summary>
internal static class EntryNodeChecks
{
    /// <summary>Checks that the entry node exists and is a trigger.</summary>
    /// <param name="entryNodeId">The entry node's id, or null when the archetype declares no entry node.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <returns>One issue when the entry node is missing or is not a trigger. Empty otherwise.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckEntryNodeExists(
        string? entryNodeId,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        IReadOnlyDictionary<string, string> labelsByNodeId)
    {
        if (entryNodeId is null)
            return [];

        nodeDescriptorsByNodeId.TryGetValue(entryNodeId, out NodeDescriptor? triggerDescriptor);

        if (triggerDescriptor is null)
        {
            return
            [
                new(
                    CheckNames.EntryNodeExists,
                    null,
                    $"the entry node '{NodeLabel.For(entryNodeId, labelsByNodeId)}' does not exist in the graph",
                    "Bind the entry node to a trigger node in the graph, or add the node the archetype names."),
            ];
        }

        if (triggerDescriptor.IsTrigger)
            return [];

        return
        [
            new(
                CheckNames.EntryNodeExists,
                null,
                $"the entry node '{NodeLabel.For(entryNodeId, labelsByNodeId)}' is not a trigger",
                "Bind the entry node to a trigger node, or replace the node with a trigger that takes the entry payload."),
        ];
    }

    /// <summary>Checks that the entry node outputs the string payload.</summary>
    /// <remarks>
    /// An entry node that is missing or not a trigger belongs to <see cref="CheckEntryNodeExists"/> and is skipped here.
    /// </remarks>
    /// <param name="entryNodeId">The entry node's id, or null when the archetype declares no entry node.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <param name="labelsByNodeId">The display label per node id.</param>
    /// <returns>One issue when no output port carries the string payload. Empty otherwise.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckEntryNodePayloadType(
        string? entryNodeId,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId,
        IReadOnlyDictionary<string, string> labelsByNodeId)
    {
        const string payloadTypeName = nameof(StringValue);

        if (entryNodeId is null)
            return [];

        nodeDescriptorsByNodeId.TryGetValue(entryNodeId, out NodeDescriptor? triggerDescriptor);

        if (triggerDescriptor is null || !triggerDescriptor.IsTrigger)
            return [];

        bool carriesPayload = triggerDescriptor.OutputPorts
            .Any(port => port.TypeName == payloadTypeName);

        if (carriesPayload)
            return [];

        string carriedTypes = string.Join("', '", triggerDescriptor.OutputPorts.Select(port => port.TypeName));
        return
        [
            new(
                CheckNames.EntryNodePayloadType,
                null,
                $"the entry node '{NodeLabel.For(entryNodeId, labelsByNodeId)}' does not output '{payloadTypeName}' (it outputs '{carriedTypes}')",
                "Bind the entry node to a trigger node whose output port carries the string payload."),
        ];
    }
}
