using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.Logic;

/// <summary>Emits the condition flag (after an optional negation) on its bool output, and an activation on the output matching the post-negation outcome.</summary>
/// <remarks>
/// The node fires when the condition flag is delivered; it carries no activation input of its own. The flag is
/// negated when the negate value field is set; the negation applies to the flag as read, before anything else.
/// The bool output always carries the post-negation outcome. A true outcome completes the node with one
/// activation on <see cref="ActivateOnTrue"/>; a false outcome completes the node with one activation on
/// <see cref="ActivateOnFalse"/>.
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

    /// <summary>The output port carrying the activation for a true post-negation outcome.</summary>
    public static readonly OutputPort<ActivationSignal> ActivateOnTrue = new("activate_on_true",
        tooltip: "The output activation, delivered only when the post-negation outcome is true");

    /// <summary>The output port carrying the activation for a false post-negation outcome.</summary>
    public static readonly OutputPort<ActivationSignal> ActivateOnFalse = new("activate_on_false",
        tooltip: "The output activation, delivered only when the post-negation outcome is false");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no free-form inputs.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port, one value field, three output ports, and the emitted event. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Logic",
        Description: "Activation gate - emits the condition flag (after negation) on bool, and an activation on activate_on_true or activate_on_false according to the outcome." +
                     "\nExample: condition = false and negate is set, then the gate reads true." +
                     "\nThe bool output passes true and the activate_on_true activation is emitted.",
        InputPorts: [Condition.ToDescriptor()],
        OutputPorts: [ActivateOnTrue.ToDescriptor(), ActivateOnFalse.ToDescriptor(), BoolOut.ToDescriptor()],
        ValueFields: [Negate.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.ConditionEvaluated)]);

    /// <summary>Routes the activation to the output matching the post-negation condition flag.</summary>
    /// <remarks>
    /// A true outcome sets <see cref="ActivateOnTrue"/> to one activation; a false outcome sets
    /// <see cref="ActivateOnFalse"/> to one activation. <see cref="BoolOut"/> always carries the
    /// post-negation outcome. The node holds no per-run state. Either outcome emits one
    /// <see cref="SemanticEventTypes.ConditionEvaluated"/> carrying the flag as evaluated and the outcome.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the condition flag and the negate value field.</param>
    /// <param name="cancellationToken">Cancels the run. Signalled when the run is stopped.</param>
    /// <returns>A completed result carrying the post-negation outcome on <see cref="BoolOut"/> and one activation on <see cref="ActivateOnTrue"/> or <see cref="ActivateOnFalse"/> according to the outcome. Fails when the condition input carries no value.</returns>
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

        outputs.Set(effective ? ActivateOnTrue : ActivateOnFalse, new ActivationSignal());

        return outputs.Complete();
    }
}
