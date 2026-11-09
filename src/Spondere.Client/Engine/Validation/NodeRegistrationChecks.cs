using Spondere.Abstractions.Nodes;
using Spondere.Core.Graphs;

namespace Spondere.Client.Engine.Validation;

/// <summary>Checks that a node's type is registered.</summary>
internal static class NodeRegistrationChecks
{
    /// <summary>Checks that a node's type is registered.</summary>
    /// <param name="node">The node to check.</param>
    /// <param name="descriptor">The node type's descriptor, or null when the type is not registered.</param>
    /// <returns>An issue naming the unregistered type, or null when the type is registered.</returns>
    internal static ValidationIssue? CheckNodeTypeRegistered(GraphNode node, NodeDescriptor? descriptor)
    {
        return descriptor is not null ? null
            : new ValidationIssue(
            "node-type-registered",
            node.NodeId,
            $"node '{NodeLabel.Of(node)}' has type '{node.NodeType}', which is not registered",
            "Register/Install the node type or remove the node from the graph.");
    }
}
