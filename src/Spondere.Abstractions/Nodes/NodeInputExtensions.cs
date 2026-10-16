namespace Spondere.Abstractions.Nodes;

/// <summary>Reads a node's inputs through the node's own declared defaults.</summary>
/// <remarks>
/// A node reads the context's inputs through this extension, so an author declares defaults on the node and
/// never passes them at the read site.
/// </remarks>
public static class NodeInputExtensions
{
    /// <summary>Starts a read of the node's inputs.</summary>
    /// <param name="node">The node whose defaults apply to the read.</param>
    /// <param name="context">The node's execution context.</param>
    /// <returns>A reader over the context's inputs. Chain <see cref="InputReader.Get{T}"/> calls, then read <see cref="InputReader.Fail"/>. Never null.</returns>
    public static InputReader ReadInputs(this INode node, INodeContext context) =>
        new(context.Inputs, node.Defaults);
}
