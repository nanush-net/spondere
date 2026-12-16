using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Feeds the window sources into one consumer. The node fires on every arrival.</summary>
/// <remarks>
/// Each delivery from a wired source starts the node once, and the delivered window is passed on unchanged.
/// When several sources deliver before the node starts, the first delivery wins. No delivery order is defined
/// between sources. Which one delivers first is a property of the run.
/// If more than one wired branch can fire, the consumer runs once per delivery. Wire mutually exclusive
/// branches - for example two activation-gated branches - to route a single outcome onward. The node
/// performs no selection of its own.
/// </remarks>
public sealed class ContextOrNode : INode
{
    /// <summary>The input port carrying the window sources. Each delivery starts the node.</summary>
    public static readonly InputPort<LlmContext> Context = new("context",
        convergence: ConvergenceSemantics.Or,
        tooltip: "Fires each time a source delivers. If several wired branches deliver, the node fires once per delivery.");

    /// <summary>The output port carrying the window that arrived.</summary>
    public static readonly OutputPort<LlmContext> ContextOut = new("context",
        tooltip: "The window that was received, passed through unchanged");

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port and one output port. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Context Management",
        Description: "Fires on every arrival and passes the delivered window on. If several wired branches can deliver, the node runs once per delivery.",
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
