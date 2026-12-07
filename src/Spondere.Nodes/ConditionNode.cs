using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes;

/// <summary>Lets an activation through while its condition flag is set; blocks it when the flag clears.</summary>
/// <remarks>
/// A true condition lets the activation pass: the node completes with one activation on <see cref="ActivationOut"/>.
/// A false condition blocks the activation: the node completes with no output and the blocked activation is forgotten.
/// The node keeps no memory of blocked activations. An activation blocked in one pass does not surface in a later pass.
/// Every evaluation emits <see cref="SemanticEventTypes.ConditionEvaluated"/> carrying the flag that was read and
/// whether the activation passed or was blocked.
/// </remarks>
public sealed class ConditionNode : INode
{
    /// <summary>The input port that activates the node.</summary>
    /// <value>Converges under Or semantics, so the node fires on whichever connected source delivers first.</value>
    public static readonly InputPort<ActivationSignal> ActivationIn = new("activation",
        convergence: ConvergenceSemantics.Or,
        tooltip: "The incoming activation, passes when the condition flag is true, blocked when false");

    /// <summary>The input port carrying the gate flag.</summary>
    /// <value>Converges under And semantics, so every connected source must deliver before the node fires.</value>
    public static readonly InputPort<BoolFlag> Condition = new("condition",
        tooltip: "The condition flag, false blocks the activation, true lets it pass");

    /// <summary>The output port carrying the passed activation.</summary>
    public static readonly OutputPort<ActivationSignal> ActivationOut = new("activation",
        tooltip: "The output activation, delivered only when the flag is true");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no free-form inputs.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares two input ports and one output port. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Logic",
        Description: "Conditioned Activation - blocks an activation while the condition flag is false, lets the activation pass when true.",
        InputPorts: [ActivationIn.ToDescriptor(), Condition.ToDescriptor()],
        OutputPorts: [ActivationOut.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.ConditionEvaluated)]);

    /// <summary>Passes the activation, or blocks it, according to the condition flag.</summary>
    /// <remarks>
    /// A true flag sets <see cref="ActivationOut"/> to one activation. A false flag completes the node with no
    /// output port set. The node holds no per-run state. Either outcome emits one
    /// <see cref="SemanticEventTypes.ConditionEvaluated"/> carrying the flag and the outcome.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the activation and the condition flag.</param>
    /// <param name="cancellationToken">Cancels the run. Signalled when the run is stopped.</param>
    /// <returns>A completed result carrying one activation on <see cref="ActivationOut"/> when the flag is true, or a completed result with no output when the flag is false. Fails when the condition input carries no value.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled before the node routes or before the event is appended.</exception>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(Condition, out BoolFlag condition);

        if (inputReader.Fail is { } fail)
            return fail;

        bool passed = condition.Value;

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.ConditionEvaluated,
            new Dictionary<string, object?>
            {
                [EventDataFields.Condition] = passed,
                [EventDataFields.Outcome] = passed ? "passed" : "blocked",
            },
            contentEntries: null,
            cancellationToken);

        if (!passed)
            return new NodeResult
            {
                Status = NodeStatus.Completed,
                Outputs = new Dictionary<string, object?>()
            };

        return NodeResult.SetOutputPort(ActivationOut, new ActivationSignal()).Complete();
    }
}
