using Spondere.Abstractions.Nodes;
using Spondere.Core.Graphs;

namespace Spondere.Client.Engine.Validation;

/// <summary>Checks that a node's type is registered.</summary>
internal static class NodeRegistrationChecks
{
    /// <summary>Checks that every node's type is registered.</summary>
    /// <param name="nodes">The graph's nodes.</param>
    /// <param name="nodeDescriptorsByNodeId">The resolved descriptor per node id.</param>
    /// <returns>One issue per unregistered node type. Empty when every node type is registered.</returns>
    internal static IReadOnlyList<ValidationIssue> CheckNodeTypeRegistered(
        IReadOnlyList<GraphNode> nodes,
        Dictionary<string, NodeDescriptor?> nodeDescriptorsByNodeId)
    {
        List<ValidationIssue> issues = [];

        foreach (GraphNode node in nodes)
        {
            ValidationIssue? issue = CheckNodeTypeRegistered(node, nodeDescriptorsByNodeId[node.NodeId]);
            if (issue is not null)
                issues.Add(issue);
        }

        return issues;
    }

    /// <summary>Checks that one node's type is registered.</summary>
    /// <param name="node">The node to check.</param>
    /// <param name="descriptor">The node type's descriptor, or null when the type is not registered.</param>
    /// <returns>An issue naming the unregistered type, or null when the type is registered.</returns>
    private static ValidationIssue? CheckNodeTypeRegistered(GraphNode node, NodeDescriptor? descriptor)
    {
        return descriptor is not null ? null
            : new ValidationIssue(
            CheckNames.NodeTypeRegistered,
            node.NodeId,
            $"node '{NodeLabel.Of(node)}' has type '{node.NodeType}', which is not registered",
            "Register or install the node type, or remove the node from the graph.");
    }
}
