using System.Text;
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

namespace Spondere.Nodes;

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
    public static readonly InputPort<LlmInferenceRequest> InferenceRequest = new("llm_inference_request", tooltip: "Spondere LLM inference request format type created by the Request Builder Node");

    /// <summary>The output port carrying the inference response.</summary>
    public static readonly OutputPort<InferenceResult> InferenceResult = new("inference_result", tooltip: "The inference result, in Spodenere's Llm Inference Response format");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no free-form inputs.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port, one output port, the inference and content-stream capabilities, and the events on its surface. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Spondere",
        Description: "Dispatches an inference request and streams the response.",
        InputPorts: [InferenceRequest.ToDescriptor()],
        OutputPorts: [InferenceResult.ToDescriptor()],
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
    /// <returns>A completed result carrying the response on <see cref="InferenceResult"/>, or a failed result when a required input is missing, the inference capability is not granted, or inference fails.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled while inference is in flight. Partial content is persisted before the exception leaves the node.</exception>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        var inputReader = this.ReadInputs(context)
            .Get(InferenceRequest, out LlmInferenceRequest request);

        if (inputReader.Fail is { } fail) return fail;

        IInferenceDispatcher? dispatcher = context.GetCapability<IInferenceDispatcher>();
        if (dispatcher is null)
            return NodeResult.Fail("Inference capability not available.");

        IContentStream? contentStream = context.GetCapability<IContentStream>();

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.InferenceStarted,
            new { model = request.Model.ToString() },
            null,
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

        // Emitting event in the order they happened in inference
        string llmModel = request.Model.ToString();

        foreach (var part in result.Parts)
        {
            switch (part.Kind)
            {
                case InferencePartKind.Content :
                    await EmitContentPartEvent(SemanticEventTypes.InferenceContent, context, ((ContentPart)part).Text!, llmModel, cancellationToken);
                    break;
                case InferencePartKind.Reasoning :
                    await EmitContentPartEvent(SemanticEventTypes.ThinkingContent, context, ((ContentPart)part).Text!, llmModel, cancellationToken);
                    break;
                case InferencePartKind.ToolCall :
                    await EmitToolCallEvent(context, (ToolCall)part, llmModel, cancellationToken);
                    break;
            }
        }

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.InferenceCompleted,
            new Dictionary<string, object?>
            {
                ["model"] = llmModel,
                ["finish_reason"] = result.FinishReason
            },
            null,
            null,
            cancellationToken);

        return NodeResult.SetOutputPort(InferenceResult, result).Complete();
    }

    private static async Task EmitContentPartEvent(string semanticEvent, INodeContext context, string content, string model, CancellationToken cancellationToken)
    {
        var (contentBytes, contentRef) = GetContentBytesAndRef(content);
        await context.EventEmitter.EmitAsync(
            semanticEvent,
            new Dictionary<string, object?>
            {
                ["model"] = model,
                [EventDataFields.ContentRef] = contentRef,
            },
            contentRef,
            contentBytes,
            cancellationToken);
    }

    private static async Task EmitToolCallEvent(INodeContext context, ToolCall toolCall, string model, CancellationToken cancellationToken)
    {
        string content = JsonSerializer.Serialize(toolCall, SpondereJson.Options);
        var (contentBytes, contentRef) = GetContentBytesAndRef(content);

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.ToolCallRequested,
            new Dictionary<string, object?>
            {
                ["model"] = model,
                [EventDataFields.ContentRef] = contentRef,
            },
            contentRef,
            contentBytes,
            cancellationToken);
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
        var (bytes, contentRef) = GetContentBytesAndRef(text);

        await context.EventEmitter.EmitAsync(
            eventType,
            new Dictionary<string, object?> { [EventDataFields.ContentRef] = contentRef },
            contentRef,
            bytes,
            CancellationToken.None);
    }

    private static (byte[], string) GetContentBytesAndRef(string content)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(content);
        string contentRef = ContentHasher.ComputeHash(bytes);
        return (bytes, contentRef);
    }

}
