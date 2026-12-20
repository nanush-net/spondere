using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.Loops;

/// <summary>Routes one loop pass back to the loop entry or out to the continuation.</summary>
/// <remarks>
/// The loop's closing node. The condition port receives the pass's continue condition, and the node emits
/// one activation on exactly one output port: a true condition routes the pass to the back-edge port, so
/// the loop runs another pass; a false condition routes the pass to the continuation port, so the walk
/// leaves the loop. The condition port converges under Or semantics, so several branches can feed the one
/// port and the node fires on whichever delivers.
/// The max port declares the loop's bound: a connected delivery wins, otherwise a config-surfaced value, and
/// unset means unbounded. The node compares the bound against the iteration it is running in, read from
/// <see cref="INodeContext.LoopContext"/>. A pass at or past the bound continues out of the loop even when
/// the condition is true, so reaching a declared maximum is the loop completing as declared. The node holds
/// no per-run state.
/// The node reads the iteration to apply the bound and reports it on no output port: the loop entry publishes
/// the current pass's iteration, so a node inside the block reads it there.
/// </remarks>
public sealed class LoopExit : INode
{
    /// <summary>The input port carrying the loop's continue condition.</summary>
    /// <value>Converges under Or semantics, so the node fires on whichever branch delivers.</value>
    public static readonly InputPort<BoolFlag> Condition = new(LoopNodeNames.ExitConditionPort,
        tooltip: "The pass's continue condition; true runs another pass, false leaves the loop");

    /// <summary>The input port carrying the loop's declared maximum.</summary>
    /// <value>Optional. A connected delivery wins, otherwise a config-surfaced value; unset means unbounded.</value>
    public static readonly InputPort<IntValue> Max = new(LoopNodeNames.ExitMaxPort,
        required: false,
        tooltip: "The loop's pass limit; a pass at or past it leaves the loop even on a true condition");

    /// <summary>The output port carrying the out-of-loop continuation activation.</summary>
    public static readonly OutputPort<ActivationSignal> Continue = new(LoopNodeNames.ExitContinuePort,
        tooltip: "The activation that continues the chain after the loop");

    /// <summary>The output port carrying the back-edge activation.</summary>
    public static readonly OutputPort<ActivationSignal> Loop = new(LoopNodeNames.ExitLoopPort,
        tooltip: "The activation that routes the pass back to the loop entry");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no free-form inputs.</value>
    public NodeDefaults? Defaults { get; } = NodeDefaults.Create()
    .SetDefault(Max, new IntValue { Value = 100 })
    .Build();

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares two input ports and two output ports. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Loops",
        Description: "Loop exit - routes back or continues on the condition and the declared maximum.",
        InputPorts: [Condition.ToDescriptor(), Max.ToDescriptor()],
        OutputPorts: [Continue.ToDescriptor(), Loop.ToDescriptor()]);

    /// <summary>Routes the pass on the condition and the declared maximum.</summary>
    /// <remarks>
    /// The node reads the condition and the iteration it runs in, then emits one activation on exactly one
    /// output port. A true condition under the bound loops; a false condition continues, and a true condition
    /// at or past the bound continues too. An output port with no activation delivers nothing, so the untaken
    /// path stays dead. The iteration gates the bound and is not published.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the condition on its input port and the loop context the node runs in.</param>
    /// <param name="cancellationToken">Cancels the run. Signalled when the run is stopped.</param>
    /// <returns>A completed result carrying one activation on <see cref="Loop"/> or <see cref="Continue"/>, or a failed result when the condition is missing or the node runs outside a loop.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled before the node routes.</exception>
    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(Condition, out BoolFlag condition)
            .GetFirst(Max, out IntValue? max);

        if (inputReader.Fail is { } fail)
            return Task.FromResult(fail);

        int? iteration = context.LoopContext.GetLoopIteration();
        if (iteration is null)
            return Task.FromResult(NodeResult.Fail("Loop exit runs outside a loop, so it has no iteration to compare."));

        bool loops = condition.Value && !IsMaxIterationReached(max, iteration.Value);

        OutputBuilder builder = loops
            ? NodeResult.SetOutputPort(Loop, new ActivationSignal())
            : NodeResult.SetOutputPort(Continue, new ActivationSignal());

        return Task.FromResult(builder.Complete());
    }

    /// <summary>Reports whether the loop has reached its declared maximum.</summary>
    /// <remarks>
    /// The iteration is zero-based and the maximum is a pass count, so the pass number a reader counts in is the
    /// iteration plus one. Comparing that against the maximum keeps a declared bound meaning the same number of
    /// passes whichever base the counter uses.
    /// </remarks>
    /// <param name="max">The loop's declared maximum, or null when the loop is unbounded.</param>
    /// <param name="iteration">The zero-based iteration the loop exit is running in.</param>
    /// <returns>True when a maximum is declared and the pass is at or past it; false otherwise.</returns>
    private static bool IsMaxIterationReached(IntValue? max, int iteration) =>
        max is not null && iteration + 1 >= max.Value;
}
