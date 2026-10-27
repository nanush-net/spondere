using Spondere.Abstractions.Nodes;

namespace Spondere.Abstractions.Events;

/// <summary>Reads the loop iteration a node or an event belongs to.</summary>
/// <remarks>
/// A node inside nested loops carries one <see cref="LoopContextEntry"/> per enclosing loop, outermost first,
/// so the iteration the node is running in now is the last entry's. Outside every loop the context is null or
/// empty.
/// The iteration is zero-based: the loop's first pass reports zero.
/// </remarks>
public static class LoopContextExtensions
{
    /// <summary>Gets the iteration of the loop the node is running in.</summary>
    /// <remarks>
    /// Nested loops report the innermost iteration, because the entries are ordered outermost first and the
    /// innermost loop is the last entry. Read it from <see cref="INodeContext.LoopContext"/> inside a node, or
    /// from <see cref="EventEnvelope.LoopContext"/> while reading the Event Stream.
    /// </remarks>
    /// <param name="loopContext">The loop context, or null outside a loop.</param>
    /// <returns>The current loop iteration, or null outside a loop.</returns>
    public static int? GetLoopIteration(this IReadOnlyList<LoopContextEntry>? loopContext)
    {
        if (loopContext is null || loopContext.Count == 0)
            return null;

        return loopContext[^1].Iteration;
    }
}
