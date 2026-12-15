using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.Inference;

/// <summary>Appends the summary instruction to the context window as a new user turn.</summary>
/// <remarks>
/// Content-producing node. Writes the instruction to the tape as a <see cref="SemanticEventTypes.SummaryPromptInserted"/>
/// event carrying the prompt's content reference, and emits the context window with the prompt appended as a
/// <c>user_input</c> item on top. The emitted event is self-cleaning: the compaction run's
/// ContentSuperseded event targets it in its cleanups.
/// The window then flows through <see cref="RequestBuilderNode"/> and <see cref="LlmNode"/>. Because the window
/// is the same one the react loop sent plus one turn, the provider's cached prefix carries over; only the new
/// turn is processed.
/// The appended turn is a new run on top of the window: a fresh <see cref="LlmContextRun"/> carrying the
/// user_input item, after the last existing run. The node has no run identity on its context, so the run
/// carries an empty run id (the same convention the extractor uses for events with no run id).
/// The synthetic item and run are not on the tape and carry no tape seq; both carry a null <c>Seq</c>.
/// The turn's text is prefixed with <see cref="SystemInstructionStamp"/> so the model can tell the instruction
/// apart from a user message; the item stays <c>user_input</c> because the adapter maps item types, not text, to provider roles.
/// The optional <see cref="Activation"/> input gates firing when wired: the node runs only when an activation
/// arrives and its other inputs are satisfied. When unwired, it fires on its other inputs alone. Wire it to the
/// upstream targeting node's directive output so the summary inference runs only when there is something to
/// summarize.
/// </remarks>
public sealed class SummaryPromptNode : INode
{
    /// <summary>The input port carrying the activation that gates firing, when wired.</summary>
    public static readonly InputPort<ActivationSignal> Activation = new("activation",
        required: false,
        tooltip: "Optional gate. When wired, the node fires only when an activation arrives and its other inputs are satisfied; when unwired, it fires on its other inputs alone");

    /// <summary>The input port carrying the context window to extend.</summary>
    public static readonly InputPort<LlmContext> Context = new("context",
        tooltip: "The conversation's Llm Context window to be summarized, built by the Chat Extractor Node");

    /// <summary>The input port carrying the summary instruction.</summary>
    public static readonly InputPort<StringValue> Prompt = new("prompt",
        tooltip: "The summary instruction, appended to the window as a new user turn");

    /// <summary>The output port carrying the context window with the prompt appended.</summary>
    public static readonly OutputPort<LlmContext> ContextOut = new("context",
        tooltip: "The conversation's Llm Context window with the summary instruction appended as the last user turn, stamped as a system instruction");

    /// <summary>Prefix that marks the appended turn as a system instruction rather than a user message.</summary>
    private const string SystemInstructionStamp = "[System: Compaction instruction]\n\n";

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no free-form inputs; its inputs arrive on its ports.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares three input ports, one output port, and the summary-prompt-inserted event on its surface. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Context Management",
        Description: "Appends the summary instruction to the context window as a new user turn and records it on the tape.",
        InputPorts: [Activation.ToDescriptor(), Context.ToDescriptor(), Prompt.ToDescriptor()],
        OutputPorts: [ContextOut.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.SummaryPromptInserted)]);

    /// <summary>Appends the prompt to the window and records it on the tape.</summary>
    /// <remarks>
    /// Steps: read the context window and the prompt; stamp the prompt with <see cref="SystemInstructionStamp"/> and
    /// store it as content; emit <see cref="SemanticEventTypes.SummaryPromptInserted"/> with the entry (the emitter
    /// stores the bytes and appends the event carrying the reference); append the stamped prompt to the window as a
    /// new run holding one <c>user_input</c> item whose content part carries that same entry; complete with the
    /// extended window on <see cref="ContextOut"/>. The stamp rides on the tape too, so the recorded prompt is what
    /// the model saw.
    /// </remarks>
    /// <param name="context">The node's execution context.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>A completed result carrying the extended window on <see cref="ContextOut"/>, or a failed result when a required input is missing.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled during emission.</exception>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(Context, out LlmContext window)
            .GetFirst(Prompt, out StringValue prompt);

        if (inputReader.Fail is { } fail)
            return fail;

        ContentEntry entry = ContentEntry.FromText(SystemInstructionStamp + prompt.Text);
        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.SummaryPromptInserted,
            null,
            [entry],
            cancellationToken);

        LlmContext extended = AppendPromptTurn(window, entry);
        return NodeResult.SetOutputPort(ContextOut, extended).Complete();
    }

    /// <summary>Appends the prompt to the window as a new run holding one user_input item.</summary>
    /// <remarks>
    /// The appended run carries an empty run id and no tape seq, like the item it holds: the turn is not on
    /// the tape, it is a view-time extension of the window the summary inference consumes. Run order is the
    /// only ordering the adapter applies, so the run is appended last.
    /// </remarks>
    /// <param name="window">The window the extractor built.</param>
    /// <param name="entry">The content entry the prompt was stored under.</param>
    /// <returns>The window with the prompt turn appended.</returns>
    private static LlmContext AppendPromptTurn(LlmContext window, ContentEntry entry)
    {
        LlmContextItem item = new()
        {
            Type = LlmContextItemTypes.UserInput,
            Seq = null,
            Content =
            [
                new InferenceContentPart
                {
                    Kind = InferencePartKind.Content,
                    Entry = entry
                }
            ]
        };

        LlmContextRun turn = new()
        {
            RunId = string.Empty,
            StartSeq = null,
            Items = [item]
        };

        return new LlmContext { Runs = [.. window.Runs, turn] };
    }
}
