using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.Logic;

/// <summary>Emits the boolean AND of the delivered flags, after the configured negation.</summary>
/// <remarks>
/// The node starts once every connected source has delivered.
/// The AND applies to the delivered values before the negation.
/// The negate value field negates the computed outcome.
/// The bool output carries the post-negation outcome.
/// A true outcome completes the node with one activation on <see cref="ActivateOnTrue"/>.
/// A false outcome completes the node with one activation on <see cref="ActivateOnFalse"/>.
/// The node holds no per-run state.
/// Every evaluation emits <see cref="SemanticEventTypes.ConditionEvaluated"/> with the statement as evaluated and the outcome.
/// </remarks>
public sealed class BoolAndNode : INode
{
    /// <summary>The input port carrying the flag sources. Converges under And semantics.</summary>
    /// <value>The node starts once every connected source has delivered. True requires every delivered flag to be true.</value>
    public static readonly InputPort<BoolFlag> BoolIn = new("bool",
        convergence: ConvergenceSemantics.And,
        tooltip: "Fires once every connected source has delivered. True only when every delivered flag is true.");

    /// <summary>The value field that negates the computed outcome.</summary>
    public static readonly ValueField<BoolFlag> Negate = new("negate", new BoolFlag { Value = false });

    /// <summary>The output port carrying the post-negation outcome.</summary>
    public static readonly OutputPort<BoolFlag> BoolOut = new("bool",
        tooltip: "Pass true when every delivered flag is true, false otherwise. Flips the result when negate is set.");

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
        Description: "Boolean AND - emits true when every delivered flag is true, false otherwise. The outcome is flipped when negate is set." +
                     "\nExample: true and false are delivered and negate is not set, then the bool output passes false." +
                     "\nThe activate_on_false activation is emitted.",
        InputPorts: [BoolIn.ToDescriptor()],
        OutputPorts: [ActivateOnTrue.ToDescriptor(), ActivateOnFalse.ToDescriptor(), BoolOut.ToDescriptor()],
        ValueFields: [Negate.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.ConditionEvaluated)]);

    /// <summary>Reads every delivered flag and emits the AND of their values.</summary>
    /// <remarks>
    /// The negation is a value field resolved through the config chain.
    /// One <see cref="SemanticEventTypes.ConditionEvaluated"/> is emitted per evaluation.
    /// The statement marks the negation inline.
    /// The bool output always carries the post-negation outcome.
    /// One activation is set on the output matching the post-negation outcome.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the delivered flags and the negate value field.</param>
    /// <param name="cancellationToken">Cancels the run. Signalled before the event is appended.</param>
    /// <returns>A completed result carrying the post-negation outcome on <see cref="BoolOut"/> and one activation on <see cref="ActivateOnTrue"/> or <see cref="ActivateOnFalse"/>. Fails when no flag is delivered.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled before the event is appended.</exception>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetAll(BoolIn, out IReadOnlyList<BoolFlag> flags);

        if (inputReader.Fail is { } fail)
            return fail;

        bool negate = ((BoolFlag)context.ValueFields[Negate.Name]).Value;

        bool result = flags.All(flag => flag.Value) ^ negate;

        string joined = string.Join(" && ", flags.Select(flag => flag.Value ? "true" : "false"));
        string statement = negate ? $"!({joined})" : joined;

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

        outputs.Set(result ? ActivateOnTrue : ActivateOnFalse, new ActivationSignal());

        return outputs.Complete();
    }
}
