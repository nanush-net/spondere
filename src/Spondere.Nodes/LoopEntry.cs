using System.Runtime.CompilerServices;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes;

/// <summary>Starts one pass of a loop body when activation arrives on its input.</summary>
/// <remarks>
/// A pass-through: the node consumes the activation and emits one activation on <see cref="ToLoopBody"/>,
/// together with the iteration the pass belongs to on <see cref="Iteration"/>.
/// The pre-loop chain and the loop's back-edge both connect to the one input port, and the port converges
/// under Or semantics, so the node fires on whichever delivers. Or convergence is required: under And
/// semantics both sources would have to deliver every round, and the back-edge only fires after a pass
/// completes. The node emits no semantic event of its own; the engine's wrapper emits the node's start
/// and completion events. The node holds no per-run state.
/// The iteration is zero-based, and the engine counts it before the node starts, so the entry reports the
/// pass it is beginning. The node reads it from <see cref="INodeContext.LoopContext"/> and reports it on an
/// output port, so a node inside the block reads the current pass's count over an edge instead of having to
/// infer it. A node in the block that needs the count wires this port into its input.
/// </remarks>
public sealed class LoopEntry : INode
{
    /// <summary>The input port that activates the node.</summary>
    /// <value>Converges under Or semantics, so the node fires on whichever source delivers.</value>
    public static readonly InputPort<ActivationSignal> Input = new(LoopNodeNames.EntryInputPort,
        convergence: ConvergenceSemantics.Or,
        tooltip: "The activation that starts a pass of the loop body, from the chain before the loop or from the back-edge");

    /// <summary>The output port that starts the loop body.</summary>
    public static readonly OutputPort<ActivationSignal> ToLoopBody = new(LoopNodeNames.EntryLoopBodyPort,
        tooltip: "The activation that starts one pass of the loop body");

    /// <summary>The output port carrying the current iteration count.</summary>
    /// <value>Zero-based, so the loop's first pass reports zero.</value>
    public static readonly OutputPort<IntValue> Iteration = new(LoopNodeNames.EntryIterationPort,
        tooltip: "The zero-based count of the pass the loop is beginning");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no free-form inputs.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port and two output ports. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Loops",
        Description: "Loop entry - fires on activation, starts the loop body, and reports the pass's iteration.",
        InputPorts: [Input.ToDescriptor()],
        OutputPorts: [Iteration.ToDescriptor(), ToLoopBody.ToDescriptor()]);

    /// <summary>Passes the activation through to the loop body and reports the pass's iteration.</summary>
    /// <remarks>
    /// The node performs no processing of its own. The activation port carries no data, so the node reads no
    /// input value; the iteration comes from the loop context the engine stamped on the context.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the loop context the node runs in.</param>
    /// <param name="cancellationToken">Cancels the run. Signalled when the run is stopped.</param>
    /// <returns>A completed result carrying one activation on <see cref="ToLoopBody"/> and the iteration on <see cref="Iteration"/>, or a failed result when the node runs outside a loop.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled before the node emits.</exception>
    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        int? iteration = context.LoopContext.GetLoopIteration();
        if (iteration is null)
            return Task.FromResult(NodeResult.Fail("Loop entry runs outside a loop, so it has no iteration to report."));

        return Task.FromResult(NodeResult
            .SetOutputPort(Iteration, new IntValue { Value = iteration.Value })
            .Set(ToLoopBody, new ActivationSignal())
            .Complete());
    }
}
