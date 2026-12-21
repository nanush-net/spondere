using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;
using Spondere.Nodes.ContextWindow.Helpers;
using Spondere.Nodes.StreamOperations;

namespace Spondere.Nodes.ContextWindow;

/// <summary>Appends an instruction turn to the context window as the last user-role turn.</summary>
/// <remarks>
/// The instruction is appended as a fresh run holding one <c>user_input</c> item with no seq. The instruction's
/// estimated cost is added to the window's token count and, when the window carries one, its estimated token count.
/// The instruction text is used verbatim; no prefix is added.
/// When <see cref="Ephemeral"/> is true (the default), the node emits <see cref="SemanticEventTypes.EphemeralInstructionInserted"/>.
/// The event never becomes a window item. When <see cref="Ephemeral"/> is false, the node emits
/// <see cref="SemanticEventTypes.InstructionInserted"/>. The event becomes a <c>user_input</c> item on the builds
/// that follow the current one.
/// When <see cref="AppendToInputContext"/> is true (the default), the outgoing window also carries the appended
/// turn. When it is false, the outgoing window is unchanged and the instruction reaches the model only through
/// the tape on a later build. Both flags may be combined freely.
/// When <see cref="Enabled"/> is false, the window passes through unchanged, no event is written, and both
/// <see cref="Appended"/> and <see cref="Recorded"/> are false. When <see cref="Activation"/> is wired, the node
/// fires only when the activation arrives. <see cref="ActivationOut"/> is delivered when the instruction is acted on.
/// When <see cref="Tags"/> carries a non-empty string, the emitted event carries the parsed tags.
/// </remarks>
public sealed class InstructionAppendNode : INode
{
    /// <summary>The input port carrying the activation that gates firing, when wired.</summary>
    public static readonly InputPort<ActivationSignal> Activation = new("activation",
        required: false,
        tooltip: "When wired, the node fires only when an activation arrives and its other inputs are satisfied. When unwired, it fires on context");

    /// <summary>The input port carrying the current context window.</summary>
    public static readonly InputPort<LlmContext> Context = new("context",
        tooltip: "The current context window. The instruction is appended to it as the last turn");

    /// <summary>The input port carrying the instruction text to append.</summary>
    public static readonly InputPort<StringValue> Instruction = new("instruction",
        tooltip: "The instruction to append as a user-role turn ahead of the inference");

    /// <summary>The input port carrying whether the instruction is appended.</summary>
    public static readonly InputPort<BoolFlag> Enabled = new("enabled",
        required: false,
        tooltip: "Whether the instruction is appended. Defaults to true. When false, the window passes through unchanged and no event is written");

    /// <summary>The input port controlling whether the instruction is ephemeral.</summary>
    public static readonly InputPort<BoolFlag> Ephemeral = new("ephemeral",
        required: false,
        tooltip: "The instruction stays out of future context windows by default. When false, the node records the instruction to the tape and it becomes a user-role window item on later builds. A persistent instruction that fires on every pass is appended and recorded on every pass");

    /// <summary>The input port controlling whether the outgoing window carries the appended turn.</summary>
    public static readonly InputPort<BoolFlag> AppendToInputContext = new("append_to_input_context",
        required: false,
        tooltip: "The outgoing window carries the appended turn by default. When false, the node writes only the event and the window passes through unchanged");

    /// <summary>The input port carrying comma-separated tags stamped on the emitted event.</summary>
    public static readonly InputPort<StringValue> Tags = new("tags",
        required: false,
        tooltip: "The node stamps these comma-separated tags on the emitted event. When unset or empty, the event carries no tags");

    /// <summary>The output port carrying the activation delivered when the instruction was acted on.</summary>
    public static readonly OutputPort<ActivationSignal> ActivationOut = new("activation",
        tooltip: "The node delivers this activation only when the instruction was acted on");

    /// <summary>The output port carrying the context window.</summary>
    public static readonly OutputPort<LlmContext> ContextOut = new("context",
        tooltip: "The context window, with the instruction turn appended when enabled and append_to_input_context is true, otherwise unchanged");

    /// <summary>The output port carrying whether an instruction was appended to the outgoing window.</summary>
    public static readonly OutputPort<BoolFlag> Appended = new("appended",
        tooltip: "The output is true when the instruction was appended to the outgoing window, and false otherwise. The node delivers it on every fire");

    /// <summary>The output port carrying whether the instruction event was recorded to the tape.</summary>
    public static readonly OutputPort<BoolFlag> Recorded = new("recorded",
        tooltip: "The output is true when the instruction event was written to the tape, and false otherwise. The node delivers it on every fire");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Enabled, ephemeral, and append_to_input_context default to true. The instruction and the tags arrive on ports.</value>
    public NodeDefaults? Defaults { get; } = NodeDefaults.Create()
        .SetDefault(Enabled, new BoolFlag { Value = true })
        .SetDefault(Ephemeral, new BoolFlag { Value = true })
        .SetDefault(AppendToInputContext, new BoolFlag { Value = true })
        .Build();

    /// <summary>The node's descriptor.</summary>
    /// <value>The descriptor declares seven input ports and four output ports, and lists both instruction events. It is never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Context Window",
        Description: "Appends an instruction turn to the context window and emits the instruction event. When disabled, the window passes through unchanged.",
        InputPorts: [Activation.ToDescriptor(), Context.ToDescriptor(), Instruction.ToDescriptor(), Enabled.ToDescriptor(), Ephemeral.ToDescriptor(), AppendToInputContext.ToDescriptor(), Tags.ToDescriptor()],
        OutputPorts: [ActivationOut.ToDescriptor(), ContextOut.ToDescriptor(), Appended.ToDescriptor(), Recorded.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.InstructionInserted), SemanticEventTypes.Describe(SemanticEventTypes.EphemeralInstructionInserted)]);

    /// <summary>Appends the instruction turn to the window, or passes the window through unchanged.</summary>
    /// <remarks>
    /// Steps:
    /// <list type="number">
    /// <item>Reads the inputs. The activation, when wired, gates the whole node.</item>
    /// <item>When <see cref="Enabled"/> is false, delivers the window unchanged, <c>appended</c> false, <c>recorded</c> false, no activation, no event.</item>
    /// <item>Otherwise emits the instruction event selected by <see cref="Ephemeral"/>, appends the instruction turn to the outgoing window when <see cref="AppendToInputContext"/> is true, and delivers <c>appended</c>, <c>recorded</c> true, and the activation.</item>
    /// </list>
    /// </remarks>
    /// <param name="context">The execution context carries the window and the instruction.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the window, the appended and recorded flags, and, when the instruction was acted on, the activation. The node fails when an input cannot be read.</returns>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(Context, out LlmContext window)
            .GetFirst(Instruction, out StringValue instruction)
            .GetFirst(Enabled, out BoolFlag enabled)
            .GetFirst(Ephemeral, out BoolFlag ephemeral)
            .GetFirst(AppendToInputContext, out BoolFlag appendToInputContext)
            .GetFirst(Tags, out StringValue? tags);

        if (inputReader.Fail is { } fail)
            return fail;

        if (!enabled.Value)
            return Passthrough(window);

        ContentEntry instructionEntry = ContentEntry.FromText(instruction.Text);

        string eventType = ephemeral.Value
            ? SemanticEventTypes.EphemeralInstructionInserted
            : SemanticEventTypes.InstructionInserted;

        Dictionary<string, object?>? eventData = BuildTagPayload(tags);

        await context.EventEmitter.EmitAsync(eventType, eventData, [instructionEntry], cancellationToken);

        LlmContext outgoing = appendToInputContext.Value
            ? AppendInstructionTurn(window, instructionEntry)
            : window;

        return NodeResult.SetOutputPort(ContextOut, outgoing)
            .Set(Appended, new BoolFlag { Value = appendToInputContext.Value })
            .Set(Recorded, new BoolFlag { Value = true })
            .Set(ActivationOut, new ActivationSignal())
            .Complete();
    }

    /// <summary>Builds the tag payload for the emitted event.</summary>
    /// <remarks>Returns null when the tags input is unset or parses to no tags, so the event carries no tags field.</remarks>
    /// <param name="tags">The raw tags input. Null when unwired or unset.</param>
    /// <returns>The tag payload, or null when there is nothing to stamp.</returns>
    private static Dictionary<string, object?>? BuildTagPayload(StringValue? tags)
    {
        IReadOnlyList<string> parsed = EventTags.Parse(tags?.Text);
        if (parsed.Count == 0)
            return null;

        Dictionary<string, object?> data = [];
        EventTags.Apply(data, parsed);
        return data;
    }

    /// <summary>Builds the result for the disabled pass-through: the window unchanged, <c>appended</c> and <c>recorded</c> false.</summary>
    /// <param name="window">The window to pass through.</param>
    /// <returns>The pass-through result.</returns>
    private static NodeResult Passthrough(LlmContext window)
        => NodeResult.SetOutputPort(ContextOut, window)
            .Set(Appended, new BoolFlag { Value = false })
            .Set(Recorded, new BoolFlag { Value = false })
            .Complete();

    /// <summary>Appends the instruction turn to the window as a fresh run holding one user_input item.</summary>
    /// <remarks>
    /// The run carries an empty run id and no tape seq. The item's text is the instruction text verbatim.
    /// The instruction's estimated cost is added to the window's token count and estimated share. The image count is unchanged.
    /// </remarks>
    /// <param name="window">The window the instruction is appended to.</param>
    /// <param name="instructionEntry">The content entry the instruction event carries.</param>
    /// <returns>The window with the instruction turn appended and the sizes updated.</returns>
    private static LlmContext AppendInstructionTurn(LlmContext window, ContentEntry instructionEntry)
    {
        InferenceContentPart part = new()
        {
            Kind = InferencePartKind.Content,
            Entry = instructionEntry
        };

        long instructionCost = ContextEstimates.EstimatePartCost(part);
        int tokenCost = (int)Math.Min(Math.Max(instructionCost, 0), int.MaxValue);

        LlmContextItem item = new()
        {
            Type = LlmContextItemTypes.UserInput,
            Seq = null,
            Content = [part],
            TokenCost = tokenCost
        };

        LlmContextRun turn = new()
        {
            RunId = string.Empty,
            StartSeq = null,
            Items = [item]
        };

        return window with
        {
            Runs = [.. window.Runs, turn],
            TokenCount = (int)Math.Min((long)window.TokenCount + tokenCost, int.MaxValue),
            EstimatedTokenCount = window.EstimatedTokenCount is int estimated ? estimated + tokenCost : null
        };
    }
}
