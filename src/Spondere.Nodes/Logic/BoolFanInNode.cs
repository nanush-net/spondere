using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.Logic;

/// <summary>Fans the flag sources into one consumer. The node fires on every arrival and does not wait for the other wired sources.</summary>
/// <remarks>
/// Each delivery from a wired source starts the node once, and the delivered flag is passed on unchanged.
/// The node does not wait for the other wired sources. No delivery order is defined between sources; which one
/// delivers first is a property of the run.
/// If a single node is wired into more than one of this node's inputs, the node fires once per delivery —
/// twice when two of that node's outputs both deliver. Wire mutually exclusive branches when the consumer must run once.
/// If more than one wired branch can fire, the consumer runs once per delivery.
/// </remarks>
public sealed class BoolFanInNode : INode
{
    /// <summary>The input port carrying the flag sources. Each delivery starts the node.</summary>
    public static readonly InputPort<BoolFlag> BoolIn = new("bool",
        convergence: ConvergenceSemantics.Or,
        tooltip: "Fires once per delivery from any wired source. Does not wait for other sources, two outputs of one node wired here fire the node once each.");

    /// <summary>The output port carrying the flag that arrived.</summary>
    public static readonly OutputPort<BoolFlag> BoolOut = new("bool",
        tooltip: "The delivered flag, passed through unchanged");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no value fields.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port and one output port. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Logic",
        Description: "Fires once per delivery from any wired source and passes the delivered flag on. Does not wait for other sources, two outputs from one source node wired in will fire it twice. Wire mutually exclusive branches.",
        InputPorts: [BoolIn.ToDescriptor()],
        OutputPorts: [BoolOut.ToDescriptor()]);

    /// <summary>Emits the delivered flag unchanged.</summary>
    /// <param name="context">The node's execution context. Carries the arriving flag.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the delivered flag, or a failed result when no input can be read.</returns>
    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(BoolIn, out BoolFlag value);

        if (inputReader.Fail is { } fail)
            return Task.FromResult(fail);

        return Task.FromResult(NodeResult.SetOutputPort(BoolOut, value).Complete());
    }
}
