using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Feeds either of two window sources into one consumer, whichever delivers first.</summary>
/// <remarks>
/// The single <see cref="Context"/> input converges under first-wins semantics: each wired source delivers
/// independently, and the node fires on the first delivery each iteration, emitting that window unchanged. When
/// both arms deliver within the same iteration, the value from the lower-ordered edge is used. Pair this with
/// mutually exclusive producers - for example two activation-gated branches - to route a chosen window onward;
/// the node performs no selection of its own.
/// </remarks>
public sealed class ContextOrNode : INode
{
    /// <summary>The input port carrying either window; whichever source delivers first in an iteration is emitted.</summary>
    public static readonly InputPort<LlmContext> Context = new("context",
        convergence: ConvergenceSemantics.Or,
        tooltip: "The window to pass on. Converges first-wins: when several sources are wired, the first delivery of the iteration is emitted; lower-ordered edges win a same-iteration tie");

    /// <summary>The output port carrying the window that arrived.</summary>
    public static readonly OutputPort<LlmContext> ContextOut = new("context",
        tooltip: "The window that was received, passed through unchanged");

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port and one output port. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Context Management",
        Description: "Passes through whichever of several wired context sources delivers first. Converges first-wins; wire mutually exclusive branches into it to route the chosen window onward.",
        InputPorts: [Context.ToDescriptor()],
        OutputPorts: [ContextOut.ToDescriptor()]);

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no value fields.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>Emits the delivered window unchanged.</summary>
    /// <param name="context">The node's execution context. Carries the arriving window.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the delivered window, or a failed result when no input can be read.</returns>
    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(Context, out LlmContext window);

        if (inputReader.Fail is { } fail)
            return Task.FromResult(fail);

        return Task.FromResult(NodeResult.SetOutputPort(ContextOut, window).Complete());
    }
}
