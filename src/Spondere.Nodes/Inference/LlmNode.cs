using System.Text.Json;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;
using Spondere.Nodes.StreamOperations;

namespace Spondere.Nodes.Inference;

/// <summary>Dispatches an inference request and streams the response.</summary>
/// <remarks>
/// Dispatch only: the node takes a composed <see cref="LlmInferenceRequest"/>, dispatches it, streams
/// tokens through <see cref="IContentStream"/>, and emits semantic events. The node does not construct the
/// request and does not read config-surfaced inputs.
/// The descriptor declares the inference and content-stream capabilities. A run that does not grant them
/// fails the node.
/// When the <see cref="Tags"/> port is wired, the tag-kind flags decide which of the pass's events carry the
/// tags on their data payload: <see cref="TagThinking"/> covers the thinking events, <see cref="TagContent"/>
/// the content events, and <see cref="TagToolCalls"/> the tool-call request. The inference-started and
/// inference-completed events never carry tags. The flags default to true, so a wired tag string tags the
/// thinking, content, and tool-call events unless a flag is set to false.
/// References the abstractions assembly only.
/// </remarks>
public sealed class LlmNode : INode
{
    /// <summary>The input port carrying the composed inference request.</summary>
    public static readonly InputPort<LlmInferenceRequest> InferenceRequest = new("request", tooltip: "Spondere LLM inference request format type created by the Request Builder Node");

    /// <summary>The output port carrying the inference response.</summary>
    public static readonly OutputPort<InferenceResult> InferenceResult = new("result", tooltip: "The inference result, in Spondere's Llm Inference Response format");

    /// <summary>The output port carrying whether the pass produced content.</summary>
    /// <remarks>False for a pass with no content parts and for a pass whose stream ended without a finish reason. Delivered on every fire.</remarks>
    public static readonly OutputPort<BoolFlag> HasContent = new("has_content",
        tooltip: "True when the pass completed with at least one content part. False for tool-only passes, passes with no content, and passes cut short without a finish reason");

    /// <summary>The input port carrying the comma-separated tags stamped on this pass's events.</summary>
    /// <remarks>Which events carry the tags is decided by <see cref="TagThinking"/>, <see cref="TagContent"/>, and <see cref="TagToolCalls"/>. When unwired, no event carries a tags field.</remarks>
    public static readonly InputPort<StringValue> Tags = new("tags",
        required: false,
        tooltip: "Comma-separated tags stamped on this inference pass's events; see tag_thinking, tag_content, and tag_tool_calls");

    /// <summary>The input port controlling whether this pass's thinking events carry the tags.</summary>
    /// <remarks>Covers the thinking-content and thinking-partial events. Defaults to true.</remarks>
    public static readonly InputPort<BoolFlag> TagThinking = new("tag_thinking",
        required: false,
        tooltip: "Whether this pass's thinking events carry the tags; defaults to true");

    /// <summary>The input port controlling whether this pass's content events carry the tags.</summary>
    /// <remarks>Covers the inference-content and inference-partial events. Defaults to true.</remarks>
    public static readonly InputPort<BoolFlag> TagContent = new("tag_content",
        required: false,
        tooltip: "Whether this pass's content events carry the tags; defaults to true");

    /// <summary>The input port controlling whether this pass's tool call requests carry the tags.</summary>
    /// <remarks>Covers the tool-call-requested event. The tool node's tool-call-completed event is not emitted by this node and carries no tags; the context window pairs the two by tool call id. Defaults to true.</remarks>
    public static readonly InputPort<BoolFlag> TagToolCalls = new("tag_tool_calls",
        required: false,
        tooltip: "Whether this pass's tool call requests carry the tags; defaults to true");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>The tag-kind flags default to true, so a wired tags string tags thinking, content, and tool-call events unless the flag is turned off. The input reader applies the defaults; the node never passes them.</value>
    public NodeDefaults? Defaults { get; } = NodeDefaults.Create()
        .SetDefault(TagThinking, new BoolFlag { Value = true })
        .SetDefault(TagContent, new BoolFlag { Value = true })
        .SetDefault(TagToolCalls, new BoolFlag { Value = true })
        .Build();

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares five input ports, two output ports, the inference and content-stream capabilities, and the events on its surface. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Inference",
        Description: "Dispatches an inference request and streams the response.",
        InputPorts: [InferenceRequest.ToDescriptor(), Tags.ToDescriptor(), TagThinking.ToDescriptor(), TagContent.ToDescriptor(), TagToolCalls.ToDescriptor()],
        OutputPorts: [InferenceResult.ToDescriptor(), HasContent.ToDescriptor()],
        Capabilities: Capability.Use<IInferenceDispatcher, IContentStream>(),
        EmittedEvents:
        [
            SemanticEventTypes.Describe(SemanticEventTypes.InferenceStarted),
            SemanticEventTypes.Describe(SemanticEventTypes.InferenceCompleted),
            SemanticEventTypes.Describe(SemanticEventTypes.InferencePartial),
            SemanticEventTypes.Describe(SemanticEventTypes.ThinkingContent),
            SemanticEventTypes.Describe(SemanticEventTypes.ThinkingPartial),
            SemanticEventTypes.Describe(SemanticEventTypes.ThinkingEncrypted),
            SemanticEventTypes.Describe(SemanticEventTypes.ToolCallRequested)
        ]);

    /// <summary>Dispatches the request and emits the run's inference events.</summary>
    /// <remarks>
    /// Emits an inference-started event, dispatches the request, then emits an inference-completed event
    /// carrying the response content reference.
    /// Thinking tokens reach the run live through the thinking content channel. When the result carries
    /// reasoning content, the node emits a thinking-content event so the projection finalizes the live
    /// trace. The node reads reasoning content from the first reasoning part only.
    /// On cancellation or inference failure no completion event fires. The node persists whatever streamed
    /// to the response and thinking channels, so partial content survives a restart. A result whose finish
    /// reason is 'load' carries no generated content; it is failed the same way as an inference failure.
    /// </remarks>
    /// <returns>A completed result carrying the response on <see cref="InferenceResult"/> and the <see cref="HasContent"/> flag, or a failed result when a required input is missing, the inference capability is not granted, inference fails, or the provider reports finish_reason 'load'.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled while inference is in flight. Partial content is persisted before the exception leaves the node.</exception>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        var inputReader = this.ReadInputs(context)
            .GetFirst(InferenceRequest, out LlmInferenceRequest request)
            .GetFirst(Tags, out StringValue? tagsValue)
            .GetFirst(TagThinking, out BoolFlag? tagThinking)
            .GetFirst(TagContent, out BoolFlag? tagContent)
            .GetFirst(TagToolCalls, out BoolFlag? tagToolCalls);

        if (inputReader.Fail is { } fail) return fail;

        IReadOnlyList<string> tags = EventTags.Parse(tagsValue?.Text);
        IReadOnlyList<string> contentTags = tagContent?.Value == true ? tags : [];
        IReadOnlyList<string> thinkingTags = tagThinking?.Value == true ? tags : [];
        IReadOnlyList<string> toolTags = tagToolCalls?.Value == true ? tags : [];

        IInferenceDispatcher? dispatcher = context.GetCapability<IInferenceDispatcher>();
        if (dispatcher is null)
            return NodeResult.Fail("Inference capability not available.");

        IContentStream? contentStream = context.GetCapability<IContentStream>();

        Dictionary<string, object?> startedData = new()
        {
            ["model"] = request.Model.ToString(),
        };

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.InferenceStarted,
            startedData,
            null,
            cancellationToken);

        // Inference with streaming
        InferenceResult result;
        try
        {
            result = await dispatcher.InvokeAsync(request, contentStream, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            await EmitPartialContentAsync(context, contentStream, contentTags, thinkingTags);
            throw;
        }
        catch (Exception ex)
        {
            await EmitPartialContentAsync(context, contentStream, contentTags, thinkingTags);
            return NodeResult.Fail($"Inference failed: {ex.Message}");
        }

        if (string.Equals(result.FinishReason, "load", StringComparison.OrdinalIgnoreCase))
            return NodeResult.Fail("The provider returned finish_reason 'load' with no content generated.");

        // Emitting event in the order they happened in inference. Tool calls are stamped with the
        // content reference of the bytes that were stored, so the result on the port and the tape event
        // point at the same content-addressed entry.
        string llmModel = request.Model.ToString();
        List<IInferencePart> parts = new(result.Parts.Count);

        foreach (var part in result.Parts)
        {
            switch (part.Kind)
            {
                case InferencePartKind.Content :
                    await EmitContentPartEvent(SemanticEventTypes.InferenceContent, context, ((InferenceContentPart)part).Entry.Text!, llmModel, contentTags, cancellationToken);
                    parts.Add(part);
                    break;
                case InferencePartKind.Reasoning :
                    if (part is InferenceContentPart reasoningPart &&
                        reasoningPart.Entry.ContentInfo.FileFormat == EncryptedReasoning.FileFormat)
                    {
                        await EmitEncryptedReasoningEvent(context, reasoningPart.Entry, llmModel, thinkingTags, cancellationToken);
                    }
                    else
                    {
                        await EmitContentPartEvent(SemanticEventTypes.ThinkingContent, context, ((InferenceContentPart)part).Entry.Text!, llmModel, thinkingTags, cancellationToken);
                    }
                    parts.Add(part);
                    break;
                case InferencePartKind.ToolCall :
                    parts.Add(await EmitToolCallEvent(context, (ToolCall)part, llmModel, toolTags, cancellationToken));
                    break;
            }
        }

        result = result with { Parts = parts };

        bool hasContent = result.FinishReason is not null
            && parts.Any(part => part is InferenceContentPart { Kind: InferencePartKind.Content });

        Dictionary<string, object?> completedData = new()
        {
            ["model"] = llmModel,
            ["finish_reason"] = result.FinishReason,
            [EventDataFields.InputTokens] = result.Usage?.InputTokens,
            [EventDataFields.OutputTokens] = result.Usage?.OutputTokens,
            [EventDataFields.CachedInputTokens] = result.Usage?.CachedInputTokens,
        };

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.InferenceCompleted,
            completedData,
            null,
            cancellationToken);

        return NodeResult.SetOutputPort(InferenceResult, result)
            .Set(HasContent, new BoolFlag { Value = hasContent })
            .Complete();
    }

    /// <summary>Emits the encrypted-reasoning event for a provider-encrypted reasoning blob.</summary>
    /// <remarks>
    /// The entry travels with its content reference so the bytes land in the content store; only the
    /// reference rides the envelope. The entry is carried as-is so the file format marker that identifies
    /// the payload as encrypted reasoning survives the round trip through the tape.
    /// </remarks>
    /// <param name="context">The node's execution context.</param>
    /// <param name="entry">The part's content entry, carrying the encrypted blob and its marker.</param>
    /// <param name="model">The requesting model.</param>
    /// <param name="tags">The tags parsed from the tags port, stamped on the event when non-empty.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    private static async Task EmitEncryptedReasoningEvent(INodeContext context, Spondere.Abstractions.Content.ContentEntry entry, string model, IReadOnlyList<string> tags, CancellationToken cancellationToken)
    {
        Dictionary<string, object?> data = new()
        {
            ["model"] = model,
        };
        EventTags.Apply(data, tags);

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.ThinkingEncrypted,
            data,
            [entry],
            cancellationToken);
    }

    /// <summary>Emits one content or thinking event for a completed part.</summary>
    /// <param name="semanticEvent">The event type to emit.</param>
    /// <param name="context">The node's execution context.</param>
    /// <param name="content">The part's text. Stored as the event's content entry.</param>
    /// <param name="model">The requesting model.</param>
    /// <param name="tags">The tags parsed from the tags port, stamped on the event when non-empty.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    private static async Task EmitContentPartEvent(string semanticEvent, INodeContext context, string content, string model, IReadOnlyList<string> tags, CancellationToken cancellationToken)
    {
        ContentEntry entry = ContentEntry.FromText(content);
        Dictionary<string, object?> data = new()
        {
            ["model"] = model,
        };
        EventTags.Apply(data, tags);

        await context.EventEmitter.EmitAsync(
            semanticEvent,
            data,
            [entry],
            cancellationToken);
    }

    /// <summary>Emits the tool call event and returns the call stamped with the event's content reference.</summary>
    /// <remarks>
    /// The call is serialized and stored before the stamp, so the stored bytes carry no content reference.
    /// The reference is the hash of those bytes. The call on the returned part carries the same reference,
    /// which is what lets consumers match the port's parts to the tape events they produced.
    /// </remarks>
    /// <param name="context">The node's execution context.</param>
    /// <param name="toolCall">The requested tool call. Serialized as the event's content entry.</param>
    /// <param name="model">The requesting model.</param>
    /// <param name="tags">The tags parsed from the tags port, stamped on the event when non-empty.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The call with its content reference set to the emitted event's reference.</returns>
    private static async Task<ToolCall> EmitToolCallEvent(INodeContext context, ToolCall toolCall, string model, IReadOnlyList<string> tags, CancellationToken cancellationToken)
    {
        string content = JsonSerializer.Serialize(toolCall, SpondereJson.Options);
        ContentEntry entry = ContentEntry.FromText(content);

        Dictionary<string, object?> data = new()
        {
            ["model"] = model,
            [EventDataFields.ToolCallId] = toolCall.Id,
            [EventDataFields.ToolName] = toolCall.Name,
        };
        EventTags.Apply(data, tags);

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.ToolCallRequested,
            data,
            [entry],
            cancellationToken);

        return toolCall with { ContentRef = entry.ContentInfo.ContentRef };
    }

    /// <summary>Persists content that streamed on an aborted or a failed inference.</summary>
    /// <remarks>
    /// The content events never fire on these paths, so without this the partial content carries no
    /// content reference and is lost on the next projection rebuild. The events are emitted with
    /// <see cref="CancellationToken.None"/> so a cancelled run token cannot block the events that report
    /// the abort.
    /// </remarks>
    /// <param name="contentStream">The run's content stream. Null when the capability was not granted, in which case nothing is emitted.</param>
    /// <param name="contentTags">The tags stamped on the content partial event when non-empty.</param>
    /// <param name="thinkingTags">The tags stamped on the thinking partial event when non-empty.</param>
    private static async Task EmitPartialContentAsync(INodeContext context, IContentStream? contentStream, IReadOnlyList<string> contentTags, IReadOnlyList<string> thinkingTags)
    {
        if (contentStream is null)
            return;

        string response = contentStream.GetChannel("response").Content;
        if (response.Length > 0)
            await EmitPartialAsync(context, SemanticEventTypes.InferencePartial, response, contentTags);

        string thinking = contentStream.GetChannel("thinking").Content;
        if (thinking.Length > 0)
            await EmitPartialAsync(context, SemanticEventTypes.ThinkingPartial, thinking, thinkingTags);
    }

    /// <summary>Emits one partial-content event for a channel's accumulated text.</summary>
    /// <param name="eventType">Semantic event type to emit.</param>
    /// <param name="text">Channel text. Must be non-empty.</param>
    /// <param name="tags">The tags parsed from the tags port, stamped on the event when non-empty.</param>
    private static async Task EmitPartialAsync(INodeContext context, string eventType, string text, IReadOnlyList<string> tags)
    {
        ContentEntry entry = ContentEntry.FromText(text);

        Dictionary<string, object?> data = new();
        EventTags.Apply(data, tags);

        await context.EventEmitter.EmitAsync(
            eventType,
            data,
            [entry],
            CancellationToken.None);
    }
}
