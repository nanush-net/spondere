using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Appends an instruction turn to the context window as the last user turn.</summary>
/// <remarks>
/// The instruction is appended as a fresh run holding one <c>user_input</c> item with no seq. The appended item
/// is marked as a system instruction, not as user speech. The instruction's estimated cost is added to the
/// window's token count and, when the window carries one, its estimated token count.
/// The event the instruction raises, <see cref="SemanticEventTypes.InstructionInserted"/>, never becomes a window
/// item; nothing downstream removes it.
/// The node fires on every pass. When <see cref="Enabled"/> is false the window passes through unchanged and
/// <see cref="Appended"/> is false; no event is written. When <see cref="Activation"/> is wired, the node fires
/// only when the activation arrives. <see cref="ActivationOut"/> is delivered only when an instruction was appended.
/// The emitted window flows on either way.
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

    /// <summary>The output port carrying the activation delivered when an instruction was appended.</summary>
    public static readonly OutputPort<ActivationSignal> ActivationOut = new("activation",
        tooltip: "Delivered only when an instruction was appended on this pass");

    /// <summary>The output port carrying the context window.</summary>
    public static readonly OutputPort<LlmContext> ContextOut = new("context",
        tooltip: "The context window, with the instruction turn appended when enabled, otherwise unchanged");

    /// <summary>The output port carrying whether an instruction was appended.</summary>
    public static readonly OutputPort<BoolFlag> Appended = new("appended",
        tooltip: "True when the instruction was appended, false otherwise. Delivered on every fire");

    /// <summary>Prefix that marks the appended turn as a system instruction rather than a user message.</summary>
    private const string InstructionStamp = "[System: Instruction]\n\n";

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>The enabled flag defaults to true. The instruction arrives on a port.</value>
    public NodeDefaults? Defaults { get; } = NodeDefaults.Create()
        .SetDefault(Enabled, new BoolFlag { Value = true })
        .Build();

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares four input ports, three output ports, and the instruction event on its surface. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Context Management",
        Description: "Appends an instruction turn to the context window and emits the instruction event. When disabled, the window passes through unchanged.",
        InputPorts: [Activation.ToDescriptor(), Context.ToDescriptor(), Instruction.ToDescriptor(), Enabled.ToDescriptor()],
        OutputPorts: [ActivationOut.ToDescriptor(), ContextOut.ToDescriptor(), Appended.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.InstructionInserted)]);

    /// <summary>Appends the instruction turn to the window, or passes the window through unchanged.</summary>
    /// <remarks>
    /// Steps:
    /// <list type="number">
    /// <item>Reads the inputs. The activation, when wired, gates the whole node.</item>
    /// <item>When <see cref="Enabled"/> is false, delivers the window unchanged, <c>appended</c> false, no activation, no event.</item>
    /// <item>Otherwise emits <see cref="SemanticEventTypes.InstructionInserted"/>, appends the instruction turn, delivers <c>appended</c> true and the activation.</item>
    /// </list>
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the window and the instruction.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the window, the appended flag, and, when an instruction was appended, the activation. Or a failed result when an input cannot be read.</returns>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(Context, out LlmContext window)
            .GetFirst(Instruction, out StringValue instruction)
            .GetFirst(Enabled, out BoolFlag enabled);

        if (inputReader.Fail is { } fail)
            return fail;

        if (!enabled.Value)
            return Passthrough(window);

        ContentEntry instructionEntry = ContentEntry.FromText(InstructionStamp + instruction.Text);

        await context.EventEmitter.EmitAsync(SemanticEventTypes.InstructionInserted, null, [instructionEntry], cancellationToken);

        LlmContext extended = AppendInstructionTurn(window, instructionEntry);

        return NodeResult.SetOutputPort(ContextOut, extended)
            .Set(Appended, new BoolFlag { Value = true })
            .Set(ActivationOut, new ActivationSignal())
            .Complete();
    }

    /// <summary>Builds the result for the disabled pass-through: the window unchanged, <c>appended</c> false.</summary>
    /// <param name="window">The window to pass through.</param>
    /// <returns>The pass-through result.</returns>
    private static NodeResult Passthrough(LlmContext window)
        => NodeResult.SetOutputPort(ContextOut, window)
            .Set(Appended, new BoolFlag { Value = false })
            .Complete();

    /// <summary>Appends the instruction turn to the window as a fresh run holding one user_input item.</summary>
    /// <remarks>
    /// The run carries an empty run id and no tape seq. The item's text is the instruction stamped with
    /// <see cref="InstructionStamp"/>. The instruction's estimated cost is added to the window's token count
    /// and estimated share. The image count is unchanged.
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
