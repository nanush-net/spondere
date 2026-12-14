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

namespace Spondere.Nodes.Inference;

/// <summary>Dispatches an inference request and streams the response.</summary>
/// <remarks>
/// Dispatch only: the node takes a composed <see cref="LlmInferenceRequest"/>, dispatches it, streams
/// tokens through <see cref="IContentStream"/>, and emits semantic events. The node does not construct the
/// request and does not read config-surfaced inputs.
/// The descriptor declares the inference and content-stream capabilities; a run that does not grant them
/// fails the node.
/// References the abstractions assembly only.
/// </remarks>
public sealed class LlmNode : INode
{
    /// <summary>The input port carrying the composed inference request.</summary>
    public static readonly InputPort<LlmInferenceRequest> InferenceRequest = new("request", tooltip: "Spondere LLM inference request format type created by the Request Builder Node");

    /// <summary>The output port carrying the inference response.</summary>
    public static readonly OutputPort<InferenceResult> InferenceResult = new("result", tooltip: "The inference result, in Spodenere's Llm Inference Response format");

    /// <summary>The output port carrying the input token count the provider reported for the request.</summary>
    /// <remarks>Set only when the provider reports usage. Absent otherwise; never written as zero when usage is missing.</remarks>
    public static readonly OutputPort<IntValue> ContextTokens = new("context_tokens", tooltip: "The number of input tokens the provider reported for the request - the size of the context window the model saw");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no free-form inputs.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port, two output ports, the inference and content-stream capabilities, and the events on its surface. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Inference",
        Description: "Dispatches an inference request and streams the response.",
        InputPorts: [InferenceRequest.ToDescriptor()],
        OutputPorts: [InferenceResult.ToDescriptor(), ContextTokens.ToDescriptor()],
        Capabilities: Capability.Use<IInferenceDispatcher, IContentStream>(),
        EmittedEvents:
        [
            SemanticEventTypes.Describe(SemanticEventTypes.InferenceStarted),
            SemanticEventTypes.Describe(SemanticEventTypes.InferenceCompleted),
            SemanticEventTypes.Describe(SemanticEventTypes.InferencePartial),
            SemanticEventTypes.Describe(SemanticEventTypes.ThinkingContent),
            SemanticEventTypes.Describe(SemanticEventTypes.ThinkingPartial),
            SemanticEventTypes.Describe(SemanticEventTypes.ToolCallRequested)
        ]);

    /// <summary>Dispatches the request and emits the run's inference events.</summary>
    /// <remarks>
    /// Emits an inference-started event, dispatches the request, then emits an inference-completed event
    /// carrying the response content reference.
    /// Thinking tokens reach the run live through the thinking content channel. When the result carries
    /// reasoning content, the node emits a thinking-completed event so the projection finalizes the live
    /// trace. The node reads reasoning content from the first reasoning part only.
    /// On cancellation or inference failure no completion event fires. The node persists whatever streamed
    /// to the response and thinking channels, so partial content survives a restart.
    /// </remarks>
    /// <returns>A completed result carrying the response on <see cref="InferenceResult"/> and, when the provider reports usage, the input token count on <see cref="ContextTokens"/>; or a failed result when a required input is missing, the inference capability is not granted, or inference fails.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled while inference is in flight. Partial content is persisted before the exception leaves the node.</exception>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        var inputReader = this.ReadInputs(context)
            .GetFirst(InferenceRequest, out LlmInferenceRequest request);

        if (inputReader.Fail is { } fail) return fail;

        IInferenceDispatcher? dispatcher = context.GetCapability<IInferenceDispatcher>();
        if (dispatcher is null)
            return NodeResult.Fail("Inference capability not available.");

        IContentStream? contentStream = context.GetCapability<IContentStream>();

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.InferenceStarted,
            new { model = request.Model.ToString() },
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
            await EmitPartialContentAsync(context, contentStream);
            throw;
        }
        catch (Exception ex)
        {
            await EmitPartialContentAsync(context, contentStream);
            return NodeResult.Fail($"Inference failed: {ex.Message}");
        }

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
                    await EmitContentPartEvent(SemanticEventTypes.InferenceContent, context, ((InferenceContentPart)part).Entry.Text!, llmModel, cancellationToken);
                    parts.Add(part);
                    break;
                case InferencePartKind.Reasoning :
                    await EmitContentPartEvent(SemanticEventTypes.ThinkingContent, context, ((InferenceContentPart)part).Entry.Text!, llmModel, cancellationToken);
                    parts.Add(part);
                    break;
                case InferencePartKind.ToolCall :
                    parts.Add(await EmitToolCallEvent(context, (ToolCall)part, llmModel, cancellationToken));
                    break;
            }
        }

        result = result with { Parts = parts };

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.InferenceCompleted,
            new Dictionary<string, object?>
            {
                ["model"] = llmModel,
                ["finish_reason"] = result.FinishReason,
                [EventDataFields.InputTokens] = result.Usage?.InputTokens,
                [EventDataFields.OutputTokens] = result.Usage?.OutputTokens,
                [EventDataFields.CachedInputTokens] = result.Usage?.CachedInputTokens,
            },
            null,
            cancellationToken);

        OutputBuilder outputs = NodeResult.SetOutputPort(InferenceResult, result);
        if (result.Usage is { } usage)
            outputs.Set(ContextTokens, new IntValue { Value = usage.InputTokens });

        return outputs.Complete();
    }

    private static async Task EmitContentPartEvent(string semanticEvent, INodeContext context, string content, string model, CancellationToken cancellationToken)
    {
        ContentEntry entry = ContentEntry.FromText(content);
        await context.EventEmitter.EmitAsync(
            semanticEvent,
            new Dictionary<string, object?>
            {
                ["model"] = model,
            },
            [entry],
            cancellationToken);
    }

    /// <summary>Emits the tool call event and returns the call stamped with the event's content reference.</summary>
    /// <remarks>
    /// The call is serialized and stored before the stamp, so the stored bytes carry no content reference;
    /// the reference is the hash of those bytes. The call on the returned part carries the same reference,
    /// which is what lets consumers match the port's parts to the tape events they produced.
    /// </remarks>
    private static async Task<ToolCall> EmitToolCallEvent(INodeContext context, ToolCall toolCall, string model, CancellationToken cancellationToken)
    {
        string content = JsonSerializer.Serialize(toolCall, SpondereJson.Options);
        ContentEntry entry = ContentEntry.FromText(content);

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.ToolCallRequested,
            new Dictionary<string, object?>
            {
                ["model"] = model,
                [EventDataFields.ToolCallId] = toolCall.Id,
                [EventDataFields.ToolName] = toolCall.Name,
            },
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
    private static async Task EmitPartialContentAsync(INodeContext context, IContentStream? contentStream)
    {
        if (contentStream is null)
            return;

        string response = contentStream.GetChannel("response").Content;
        if (response.Length > 0)
            await EmitPartialAsync(context, SemanticEventTypes.InferencePartial, response);

        string thinking = contentStream.GetChannel("thinking").Content;
        if (thinking.Length > 0)
            await EmitPartialAsync(context, SemanticEventTypes.ThinkingPartial, thinking);
    }

    /// <summary>Emits one partial-content event for a channel's accumulated text.</summary>
    /// <param name="eventType">Semantic event type to emit.</param>
    /// <param name="text">Channel text. Must be non-empty.</param>
    private static async Task EmitPartialAsync(INodeContext context, string eventType, string text)
    {
        ContentEntry entry = ContentEntry.FromText(text);

        await context.EventEmitter.EmitAsync(
            eventType,
            new Dictionary<string, object?>(),
            [entry],
            CancellationToken.None);
    }
}
