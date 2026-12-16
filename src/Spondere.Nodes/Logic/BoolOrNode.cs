using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.Logic;

/// <summary>Emits the boolean OR of its two inputs, after applying the configured negations, and an activation when the result is true.</summary>
/// <remarks>
/// Each input is negated when its negation value field is set; the negation applies to the value as read,
/// before the OR. The bool output carries the result always; the activation output fires only when the
/// result is true. The node holds no per-run state. Every evaluation emits
/// <see cref="SemanticEventTypes.ConditionEvaluated"/> carrying the statement as it was evaluated - negations
/// marked inline - and the boolean outcome.
/// </remarks>
public sealed class BoolOrNode : INode
{
    /// <summary>The first input of the OR.</summary>
    public static readonly InputPort<BoolFlag> A = new("a",
        tooltip: "The first input");

    /// <summary>The second input of the OR.</summary>
    public static readonly InputPort<BoolFlag> B = new("b",
        tooltip: "The second input");

    /// <summary>When set, the first input is negated after it is read.</summary>
    public static readonly ValueField<BoolFlag> NegateA = new("negate_a", new BoolFlag { Value = false });

    /// <summary>When set, the second input is negated after it is read.</summary>
    public static readonly ValueField<BoolFlag> NegateB = new("negate_b", new BoolFlag { Value = false });

    /// <summary>The output port carrying the result.</summary>
    public static readonly OutputPort<BoolFlag> BoolOut = new("bool",
        tooltip: "Pass true when any input(after its negation) is true, false otherwise.");

    /// <summary>The output port carrying the activation.</summary>
    public static readonly OutputPort<ActivationSignal> ActivationOut = new("activation",
        tooltip: "The activation, delivered only when the result is true");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. Both inputs are required and the negations are value fields.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares two input ports, two value fields, two output ports, and the emitted event. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Logic",
        Description: "Boolean OR - emits true when either input(after negation) is true, false otherwise." +
                     "\nExample: a = false, b = true and is negated then b = false." +
                     "\nThe bool output passes false and no activation is emitted.",
        InputPorts: [A.ToDescriptor(), B.ToDescriptor()],
        OutputPorts: [ActivationOut.ToDescriptor(), BoolOut.ToDescriptor()],
        ValueFields: [NegateA.ToDescriptor(), NegateB.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.ConditionEvaluated)]);

    /// <summary>Reads both inputs, applies the negations, and emits the OR.</summary>
    /// <remarks>
    /// Both negations are value fields, resolved through the config chain. Emits one
    /// <see cref="SemanticEventTypes.ConditionEvaluated"/> carrying the evaluated statement and the outcome.
    /// The bool output always carries the result; the activation output carries an activation only when the
    /// result is true.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries both inputs and the negation value fields.</param>
    /// <param name="cancellationToken">Cancels the run. Signalled before the event is appended.</param>
    /// <returns>A completed result carrying the OR on <see cref="BoolOut"/> and, when the result is true, an activation on <see cref="ActivationOut"/>. Fails when either input carries no value.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled before the event is appended.</exception>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(A, out BoolFlag a)
            .GetFirst(B, out BoolFlag b);

        if (inputReader.Fail is { } fail)
            return fail;

        bool negateA = ((BoolFlag)context.ValueFields[NegateA.Name]).Value;
        bool negateB = ((BoolFlag)context.ValueFields[NegateB.Name]).Value;

        bool effectiveA = a.Value ^ negateA;
        bool effectiveB = b.Value ^ negateB;
        bool result = effectiveA || effectiveB;

        string statement = $"{Operand(a.Value, negateA)} || {Operand(b.Value, negateB)}";

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.ConditionEvaluated,
            new Dictionary<string, object?>
            {
                [EventDataFields.Statement] = statement,
                [EventDataFields.Outcome] = result ? "true" : "false",
            },
            contentEntries: null,
            cancellationToken);

        OutputBuilder outputs = NodeResult.SetOutputPort(BoolOut, new BoolFlag { Value = result });

        if (result)
            outputs.Set(ActivationOut, new ActivationSignal());

        return outputs.Complete();
    }

    /// <summary>Renders one operand as it was evaluated, negation marked inline.</summary>
    /// <param name="value">The operand's raw value.</param>
    /// <param name="negated">Whether the operand was negated.</param>
    /// <returns>The operand as <c>true</c>/<c>false</c>, prefixed with <c>!</c> when negated.</returns>
    private static string Operand(bool value, bool negated) =>
        (negated ? "!" : string.Empty) + (value ? "true" : "false");
}
