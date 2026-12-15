using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Selects between two context windows by a boolean flag.</summary>
/// <remarks>
/// Both inputs must be delivered before the node fires — the engine waits on every connected port, so both arms
/// must produce a window every pass. The flag picks which window is emitted unchanged: false passes
/// <see cref="ContextA"/>, true passes <see cref="ContextB"/>. The node inspects nothing; it is a pure route.
/// Branching lives in whatever produces the flag.
/// Every selection emits <see cref="SemanticEventTypes.ConditionEvaluated"/>: <see cref="EventDataFields.Condition"/>
/// carries the flag as read, <see cref="EventDataFields.Statement"/> names the arm that was selected, and
/// <see cref="EventDataFields.Outcome"/> carries <c>true</c> or <c>false</c> following the boolean-logic convention.
/// </remarks>
public sealed class ContextSelectNode : INode
{
    /// <summary>The input port carrying the window selected when the flag is false.</summary>
    public static readonly InputPort<LlmContext> ContextA = new("context_a",
        tooltip: "The context window emitted when select is false");

    /// <summary>The input port carrying the window selected when the flag is true.</summary>
    public static readonly InputPort<LlmContext> ContextB = new("context_b",
        tooltip: "The context window emitted when select is true");

    /// <summary>The input port carrying the selection flag.</summary>
    public static readonly InputPort<BoolFlag> Select = new("select",
        tooltip: "Which context window to emit: false for context_a, true for context_b");

    /// <summary>The output port carrying the selected window.</summary>
    public static readonly OutputPort<LlmContext> Context = new("context",
        tooltip: "The selected window, passed through unchanged");

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares three input ports, one output port, and the condition-evaluated event on its surface. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Context Management",
        Description: "Selects between two context windows by a boolean flag: false passes context_a, true passes context_b. Both A & B must deliver a context window every iteration.",
        InputPorts: [ContextA.ToDescriptor(), ContextB.ToDescriptor(), Select.ToDescriptor()],
        OutputPorts: [Context.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.ConditionEvaluated)]);

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no value fields.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>Selects the window named by the flag and emits it unchanged.</summary>
    /// <remarks>Emits <see cref="SemanticEventTypes.ConditionEvaluated"/> with the flag, the selected arm, and the boolean outcome.</remarks>
    /// <param name="context">The node's execution context. Carries both windows and the select flag.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the selected window, or a failed result when an input cannot be read.</returns>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(ContextA, out LlmContext contextA)
            .GetFirst(ContextB, out LlmContext contextB)
            .GetFirst(Select, out BoolFlag select);

        if (inputReader.Fail is { } fail)
            return fail;

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.ConditionEvaluated,
            new Dictionary<string, object?>
            {
                [EventDataFields.Condition] = select.Value,
                [EventDataFields.Statement] = select.Value ? "context_b" : "context_a",
                [EventDataFields.Outcome] = select.Value ? "true" : "false",
            },
            contentEntries: null,
            cancellationToken);

        return NodeResult.SetOutputPort(Context, select.Value ? contextB : contextA).Complete();
    }
}
