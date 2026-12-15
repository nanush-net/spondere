using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Passes a context window through only when a condition flag is true.</summary>
/// <remarks>
/// The node completes with no outputs when the flag is false, so downstream nodes connected to the emitted
/// context do not fire that iteration — the flag gates the branch, not the nodes' existence. The flag is
/// negated when the <see cref="Negate"/> value field is set; the negation applies to the flag as read, before
/// anything else. The window is passed through unchanged when the post-negation flag is true. Every evaluation
/// emits <see cref="SemanticEventTypes.ConditionEvaluated"/> carrying the post-negation flag and whether it
/// passed or was blocked.
/// </remarks>
public sealed class ContextGateNode : INode
{
    /// <summary>The input port carrying the window to gate.</summary>
    public static readonly InputPort<LlmContext> Context = new("context",
        tooltip: "The window to pass on when the condition is true");

    /// <summary>The input port carrying the gate flag.</summary>
    public static readonly InputPort<BoolFlag> Condition = new("condition",
        tooltip: "The gate flag: true passes the window on, false blocks it");

    /// <summary>The output port carrying the window when the flag is true.</summary>
    public static readonly OutputPort<LlmContext> ContextOut = new("context",
        tooltip: "The window, present only when the condition (after negation) was true");

    /// <summary>When set, the condition flag is negated after it is read.</summary>
    public static readonly ValueField<BoolFlag> Negate = new("negate",
        new BoolFlag { Value = false });

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares two input ports, one output port, one value field, and the condition-evaluated event on its surface. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Context Management",
        Description: "Passes the context window through only when the condition flag is true (after the optional negation); when false, completes without emitting, so downstream nodes do not fire.",
        InputPorts: [Context.ToDescriptor(), Condition.ToDescriptor()],
        OutputPorts: [ContextOut.ToDescriptor()],
        ValueFields: [Negate.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.ConditionEvaluated)]);

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The negate toggle is a value field.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>Passes the window when the post-negation flag is true; otherwise completes with no outputs.</summary>
    /// <remarks>
    /// A true post-negation flag emits the window on <see cref="ContextOut"/>; a false flag completes with no
    /// outputs, leaving connected downstream nodes unsatisfied for this iteration. Both cases emit
    /// <see cref="SemanticEventTypes.ConditionEvaluated"/> with the post-negation flag and the outcome.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the window, the gate flag, and the negate value field.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the window when the post-negation flag is true, no outputs when it is false, or a failed result when an input cannot be read.</returns>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(Context, out LlmContext window)
            .GetFirst(Condition, out BoolFlag condition);

        if (inputReader.Fail is { } fail)
            return fail;

        bool negate = ((BoolFlag)context.ValueFields[Negate.Name]).Value;
        bool passed = condition.Value ^ negate;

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
            return NodeResult.Complete();

        return NodeResult.SetOutputPort(ContextOut, window).Complete();
    }
}
