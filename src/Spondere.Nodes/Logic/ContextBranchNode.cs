using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.Logic;

/// <summary>Routes the context window down one of two branches on a flag: true delivers on on_true, false on on_false.</summary>
/// <remarks>
/// The flag selects the branch; the window is passed on unchanged. Exactly one output fires per run; the other
/// stays silent, so nodes wired to the silent branch do not run that iteration. Every evaluation emits
/// <see cref="SemanticEventTypes.ConditionEvaluated"/> carrying the flag and the branch the window was routed to.
/// </remarks>
public sealed class ContextBranchNode : INode
{
    /// <summary>The input port carrying the window to route.</summary>
    public static readonly InputPort<LlmContext> Context = new("context",
        tooltip: "The window to branch");

    /// <summary>The input port carrying the branch flag.</summary>
    public static readonly InputPort<BoolFlag> Condition = new("condition",
        tooltip: "The branch flag: true routes the window to on_true, false routes it to on_false");

    /// <summary>The output port carrying the window when the flag is true.</summary>
    public static readonly OutputPort<LlmContext> OnTrue = new("on_true",
        tooltip: "The window, delivered only when the condition is true");

    /// <summary>The output port carrying the window when the flag is false.</summary>
    public static readonly OutputPort<LlmContext> OnFalse = new("on_false",
        tooltip: "The window, delivered only when the condition is false");

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares two input ports, two output ports, and the condition-evaluated event. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Logic",
        Description: "Routes the context window to on_true when the condition is true, to on_false when false. Exactly one output fires per run, the other stays silent.",
        InputPorts: [Context.ToDescriptor(), Condition.ToDescriptor()],
        OutputPorts: [OnTrue.ToDescriptor(), OnFalse.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.ConditionEvaluated)]);

    /// <summary>The node's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no value fields.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>Routes the window to the branch the flag selects.</summary>
    /// <remarks>
    /// A true flag emits the window on <see cref="OnTrue"/>; a false flag emits it on <see cref="OnFalse"/>.
    /// Both cases emit <see cref="SemanticEventTypes.ConditionEvaluated"/> with the flag and the branch taken.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the window and the branch flag.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the window on the selected output, or a failed result when an input cannot be read.</returns>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(Context, out LlmContext window)
            .GetFirst(Condition, out BoolFlag condition);

        if (inputReader.Fail is { } fail)
            return fail;

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.ConditionEvaluated,
            new Dictionary<string, object?>
            {
                [EventDataFields.Condition] = condition.Value,
                [EventDataFields.Outcome] = condition.Value ? "true" : "false",
            },
            contentEntries: null,
            cancellationToken);

        return condition.Value
            ? NodeResult.SetOutputPort(OnTrue, window).Complete()
            : NodeResult.SetOutputPort(OnFalse, window).Complete();
    }
}
