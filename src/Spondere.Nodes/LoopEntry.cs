using System.Runtime.CompilerServices;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes;

/// <summary>Starts one pass of a loop body when activation arrives on its input.</summary>
/// <remarks>
/// A pass-through: the node consumes the activation and emits one activation on <see cref="ToLoopBody"/>.
/// The pre-loop chain and the loop's back-edge both connect to the one input port, and the port converges
/// under Or semantics, so the node fires on whichever delivers. Or convergence is required: under And
/// semantics both sources would have to deliver every round, and the back-edge only fires after a pass
/// completes. The node emits no semantic event of its own; the engine's wrapper emits the node's start
/// and completion events. The node holds no per-run state.
/// </remarks>
public sealed class LoopEntry : INode
{
    /// <summary>The input port that activates the node.</summary>
    /// <value>Converges under Or semantics, so the node fires on whichever source delivers.</value>
    public static readonly InputPort<ActivationSignal> Input = new(LoopNodeNames.EntryInputPort, Convergence: ConvergenceSemantics.Or);

    /// <summary>The output port that starts the loop body.</summary>
    public static readonly OutputPort<ActivationSignal> ToLoopBody = new(LoopNodeNames.EntryLoopBodyPort);

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no free-form inputs.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port and one output port. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Loops",
        Description: "Loop entry - fires on activation and starts the loop body.",
        InputPorts: [Input.ToDescriptor()],
        OutputPorts: [ToLoopBody.ToDescriptor()]);

    /// <summary>Passes the activation through to the loop body.</summary>
    /// <remarks>The node performs no processing. The activation port carries no data, so the node reads no input value.</remarks>
    /// <param name="context">The node's execution context. Carries no data the node reads.</param>
    /// <param name="cancellationToken">Cancels the run. Signalled when the run is stopped.</param>
    /// <returns>A completed result carrying one activation on <see cref="ToLoopBody"/>. Never fails.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled before the node emits.</exception>
    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(NodeResult.SetOutputPort(ToLoopBody, new ActivationSignal()).Complete());
    }
}
