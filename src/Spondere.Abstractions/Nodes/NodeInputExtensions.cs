namespace Spondere.Abstractions.Nodes;

// Node-side input reading. The node reads the context's inputs through its own
// declared defaults, so an author only declares Defaults and never passes them
// at the call site.
public static class NodeInputExtensions
{
    public static InputReader ReadInputs(this INode node, INodeContext context) =>
        new(context.Inputs, node.Defaults);
}
