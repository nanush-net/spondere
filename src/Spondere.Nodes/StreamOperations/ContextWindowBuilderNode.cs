using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Reads the Event Stream and produces the conversation's Llm Context window.</summary>
/// <remarks>
/// When the <c>stamp_seqs</c> flag is set, each item's content text carries a <c>[seq: N]</c> prefix so the model
/// can target items by seq.
/// Maps the conversation's content-bearing events onto the conventional item types an adapter understands:
/// user_input, assistant_response, and thinking. The node reads the Event Stream and ignores the content
/// on the activation port, which carries activation only.
/// Tool call and tool result items carry their structured fields in the item's properties bag, so an
/// adapter can rebuild the provider's tool-calling shape.
/// The window's items, costs, and token count are built by <see cref="SupersedeWalk"/>; InferenceCompleted
/// reports on the tape feed the walk's window measurement.
/// </remarks>
public sealed class ContextWindowBuilderNode : EventStreamReaderNode
{
    /// <summary>The input port that activates the node.</summary>
    public static readonly InputPort<ActivationSignal> Activation = new("activation",
        tooltip: "The activation that starts the read of the Event Stream");

    /// <summary>The input port controlling whether thinking items enter the context window.</summary>
    public static readonly InputPort<BoolFlag> IncludeThinking = new("include_thinking",
        required: false,
        tooltip: "Whether the conversation's thinking items enter the context window; defaults to true");

    /// <summary>The input port controlling whether tool call items enter the context window.</summary>
    public static readonly InputPort<BoolFlag> IncludeToolCalls = new("include_tool_calls",
        required: false,
        tooltip: "Whether the conversation's tool call and tool result items enter the context window; defaults to true");

    /// <summary>The input port controlling whether each item's content text carries a seq marker.</summary>
    public static readonly InputPort<BoolFlag> StampSeqs = new("stamp_seqs",
        required: false,
        tooltip: "Prepend a [seq: N] marker to each item's content text, used for agent managed compaction and when the model needs to know the event seq");

    /// <summary>The output port carrying the produced context window.</summary>
    public static readonly OutputPort<LlmContext> Context = new("context",
        tooltip: "The conversation's Llm Context window, grouped into runs and ordered by sequence");

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares four input ports, one output port, and the stream-access capability. Never null.</value>
    public override NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Context Management",
        Description: "Reads the Event Stream and produces the Llm Context window.",
        InputPorts: [Activation.ToDescriptor(), IncludeThinking.ToDescriptor(), IncludeToolCalls.ToDescriptor(), StampSeqs.ToDescriptor()],
        OutputPorts: [Context.ToDescriptor()],
        Capabilities: Capability.Use<IEventStreamAccess>(),
        EmittedEvents:
        [
            SemanticEventTypes.Describe(SemanticEventTypes.ContextExtractionIssue)
        ]);

    /// <summary>The node author's default values for the inclusion flags and the stamp flag.</summary>
    /// <value>The inclusion flags default to true, so an unset flag keeps its item type; the stamp flag defaults to false, so items carry no marker unless asked. The input reader applies the defaults; the node never passes them.</value>
    public override NodeDefaults? Defaults { get; } = NodeDefaults.Create()
        .SetDefault(IncludeThinking, new BoolFlag { Value = true })
        .SetDefault(IncludeToolCalls, new BoolFlag { Value = true })
        .SetDefault(StampSeqs, new BoolFlag { Value = false })
        .Build();

    /// <summary>Selects the event types to read from the conversation.</summary>
    /// <remarks>
    /// Always reads user input, persisted instruction turns, settled response content, partial inference, ContentSuperseded, and InferenceCompleted
    /// (the last carries the provider's token reports for the window measurement). Thinking events are added when
    /// the thinking flag is set; tool call and tool result events are added when the tool flag is set.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the inclusion flags.</param>
    /// <param name="filter">The populated filter.</param>
    /// <returns>Null when the filter is populated, or a failed result when an inclusion flag cannot be read.</returns>
    protected override NodeResult? TryBuildReadFilter(INodeContext context, out EventFilter filter)
    {
        var inputReader = this.ReadInputs(context)
            .GetFirst(IncludeThinking, out BoolFlag includeThinking)
            .GetFirst(IncludeToolCalls, out BoolFlag includeToolCalls);

        if (inputReader.Fail is { } fail)
        {
            filter = null!;
            return fail;
        }

        List<string> eventTypes =
        [
            SemanticEventTypes.TriggerInputReceived,
            SemanticEventTypes.InstructionInserted,
            SemanticEventTypes.InferenceContent,
            SemanticEventTypes.InferencePartial,
            SemanticEventTypes.ContentSuperseded,
            SemanticEventTypes.InferenceCompleted
        ];

        if (includeThinking.Value)
        {
            eventTypes.Add(SemanticEventTypes.ThinkingContent);
            eventTypes.Add(SemanticEventTypes.ThinkingPartial);
        }

        if (includeToolCalls.Value)
        {
            eventTypes.Add(SemanticEventTypes.ToolCallRequested);
            eventTypes.Add(SemanticEventTypes.ToolCallCompleted);
        }

        filter = new EventFilter { EventTypes = eventTypes };
        return null;
    }

    /// <summary>Builds the context window by walking the events through the supersede walk.</summary>
    /// <remarks>
    /// A content reference that does not resolve fails the node; the failure message names the reference.
    /// A supersede operation the walk cannot apply is skipped and recorded on the tape; the walk continues.
    /// </remarks>
    /// <param name="context">The node's execution context.</param>
    /// <param name="events">The events the filter matched, in append order.</param>
    /// <param name="access">The stream access the node read with, for resolving content.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A completed result carrying the context window, or a failed result naming the content reference that did not resolve or whose inputs are unreadable.</returns>
    protected override async Task<NodeResult> BuildResultAsync(
        INodeContext context,
        IReadOnlyList<EventEnvelope> events,
        IEventStreamAccess access,
        CancellationToken cancellationToken)
    {
        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(StampSeqs, out BoolFlag stampSeqs);

        if (inputReader.Fail is { } fail)
            return fail;

        SupersedeWalk walk = new(context.EventEmitter);
        WindowBuildResult result = await walk.ExecuteWalkAsync(events, access, stampSeqs.Value, cancellationToken);
        if (result.Failure is not null)
            return NodeResult.Fail(result.Failure);

        IReadOnlyList<LlmContextRun> runs = result.Runs!;
        return NodeResult.SetOutputPort(Context, new LlmContext
        {
            Runs = runs,
            TokenCount = (int)Math.Min(Math.Max(result.TokenCount, 0L), int.MaxValue),
            ImageCount = ContextEstimates.CountImages(runs),
            EstimatedTokenCount = (int)Math.Min(Math.Max(result.EstimatedTokenCount, 0L), int.MaxValue)
        }).Complete();
    }
}
