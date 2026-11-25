using System.Text;
using Spondere.Abstractions.Content;

namespace Spondere.Abstractions.Nodes;

public static class NodeUtils
{
    public static (byte[], string) GetContentBytesAndRef(string content)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(content);
        string contentRef = ContentHasher.ComputeHash(bytes);
        return (bytes, contentRef);
    }

   /// <summary>Starts a read of the node's inputs.</summary>
    /// <param name="node">The node whose defaults apply to the read.</param>
    /// <param name="context">The node's execution context.</param>
    /// <returns>A reader over the context's inputs. Chain <see cref="InputReader.GetFirst{T}"/> or <see cref="InputReader.GetAll{T}"/>calls, then read <see cref="InputReader.Fail"/>. Never null.</returns>
    public static InputReader ReadInputs(this INode node, INodeContext context) =>
        new(context.Inputs, node.Defaults);
}
