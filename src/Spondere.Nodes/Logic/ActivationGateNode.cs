using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.Logic;

/// <summary>Emits the condition flag (after an optional negation) on its bool output, and an activation when it is true.</summary>
/// <remarks>
/// The node fires when the condition flag is delivered; it carries no activation input of its own. The flag is
/// negated when the negate value field is set; the negation applies to the flag as read, before anything else.
/// The bool output always carries the post-negation outcome. A true outcome completes the node with one
/// activation on <see cref="ActivationOut"/>; a false outcome completes the node with no activation.
/// Every evaluation emits <see cref="SemanticEventTypes.ConditionEvaluated"/> carrying the flag as evaluated
/// and whether the activation passed or was blocked.
/// </remarks>
public sealed class ActivationGateNode : INode
{
    /// <summary>The input port carrying the gate flag.</summary>
    /// <value>Converges under Or semantics (the default): the node fires when a flag arrives and does not wait for other connected sources. When several sources deliver into one batch, the first in edge order is the flag that is evaluated. Connected sources are not combined - each batch is one evaluation, negation applied per evaluation.</value>
    public static readonly InputPort<BoolFlag> Condition = new("condition",
        tooltip: "The condition flag; negated before evaluation when negate is set");

    /// <summary>When set, the condition flag is negated after it is read.</summary>
    public static readonly ValueField<BoolFlag> Negate = new("negate", new BoolFlag { Value = false });

    /// <summary>The output port carrying the post-negation outcome.</summary>
    public static readonly OutputPort<BoolFlag> BoolOut = new("bool",
        tooltip: "Pass true when the condition is true after negation, false otherwise.");

    /// <summary>The output port carrying the passed activation.</summary>
    public static readonly OutputPort<ActivationSignal> ActivationOut = new("activation",
        tooltip: "The output activation, delivered only when the post-negation outcome is true");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no free-form inputs.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port, one value field, two output ports, and the emitted event. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Logic",
        Description: "Activation gate - emits the condition flag (after negation) on bool, and an activation when it is true, nothing otherwise." +
                     "\nExample: condition = false and negate is set, then the gate reads true." +
                     "\nThe bool output passes true and the activation is emitted.",
        InputPorts: [Condition.ToDescriptor()],
        OutputPorts: [ActivationOut.ToDescriptor(), BoolOut.ToDescriptor()],
        ValueFields: [Negate.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.ConditionEvaluated)]);

    /// <summary>Passes the activation, or blocks it, according to the post-negation condition flag.</summary>
    /// <remarks>
    /// A true outcome sets <see cref="ActivationOut"/> to one activation; a false outcome completes the node
    /// with no activation. <see cref="BoolOut"/> always carries the post-negation outcome. The node holds no
    /// per-run state. Either outcome emits one <see cref="SemanticEventTypes.ConditionEvaluated"/> carrying
    /// the flag as evaluated and the outcome.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the condition flag and the negate value field.</param>
    /// <param name="cancellationToken">Cancels the run. Signalled when the run is stopped.</param>
    /// <returns>A completed result carrying the post-negation outcome on <see cref="BoolOut"/> and, when true, one activation on <see cref="ActivationOut"/>. Fails when the condition input carries no value.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled before the node routes or before the event is appended.</exception>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(Condition, out BoolFlag condition);

        if (inputReader.Fail is { } fail)
            return fail;

        bool negate = ((BoolFlag)context.ValueFields[Negate.Name]).Value;
        bool effective = condition.Value ^ negate;

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.ConditionEvaluated,
            new Dictionary<string, object?>
            {
                [EventDataFields.Condition] = effective,
                [EventDataFields.Outcome] = effective ? "passed" : "blocked",
            },
            contentEntries: null,
            cancellationToken);

        OutputBuilder outputs = NodeResult.SetOutputPort(BoolOut, new BoolFlag { Value = effective });

        if (effective)
            outputs.Set(ActivationOut, new ActivationSignal());

        return outputs.Complete();
    }
}
