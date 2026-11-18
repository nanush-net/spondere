using System.Text;
using Spondere.Abstractions;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;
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
    public static readonly OutputPort<LlmInferenceResponse> InferenceResponse = new("llm_inference_response", tooltip: "A single response returned from inference, in Spodenere's Llm Inference Response format");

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
        OutputPorts: [InferenceResponse.ToDescriptor()],
        Capabilities: Capability.Use<IInferenceDispatcher, IContentStream>(),
        EmittedEvents:
        [
            SemanticEventTypes.Describe(SemanticEventTypes.InferenceStarted),
            SemanticEventTypes.Describe(SemanticEventTypes.InferenceCompleted),
            SemanticEventTypes.Describe(SemanticEventTypes.InferencePartial),
            SemanticEventTypes.Describe(SemanticEventTypes.ThinkingStarted),
            SemanticEventTypes.Describe(SemanticEventTypes.ThinkingCompleted),
            SemanticEventTypes.Describe(SemanticEventTypes.ThinkingPartial),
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
    /// <returns>A completed result carrying the response on <see cref="InferenceResponse"/>, or a failed result when a required input is missing, the inference capability is not granted, or inference fails.</returns>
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

        string? reasoningText = null;

        if (result.Reasoning is { Count: > 0 })
        {
            reasoningText = result.Reasoning[0].Text ?? string.Empty;
            if (reasoningText.Length > 0)
            {
                byte[] reasoningBytes = Encoding.UTF8.GetBytes(reasoningText);
                string reasoningRef = ContentHasher.ComputeHash(reasoningBytes);

                await context.EventEmitter.EmitAsync(
                    SemanticEventTypes.ThinkingCompleted,
                    new Dictionary<string, object?>
                    {
                        ["model"] = request.Model.ToString(),
                        [EventDataFields.ContentRef] = reasoningRef,
                    },
                    reasoningRef,
                    reasoningBytes,
                    cancellationToken);
            }
        }

        string responseText = result.Content.Count > 0 ? result.Content[0].Text ?? string.Empty : string.Empty;
        byte[] responseBytes = Encoding.UTF8.GetBytes(responseText);
        string contentRef = ContentHasher.ComputeHash(responseBytes);

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.InferenceCompleted,
            new Dictionary<string, object?>
            {
                ["model"] = request.Model.ToString(),
                ["finish_reason"] = result.FinishReason,
                [EventDataFields.ContentRef] = contentRef,
            },
            contentRef,
            responseBytes,
            cancellationToken);

        return NodeResult.SetOutputPort(InferenceResponse, new LlmInferenceResponse { Text = responseText , Reasoning = reasoningText}).Complete();
    }

    /// <summary>Persists content that streamed before an abort or a failure.</summary>
    /// <remarks>
    /// The completion events never fire on these paths, so without this the partial content carries no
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
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        string contentRef = ContentHasher.ComputeHash(bytes);

        await context.EventEmitter.EmitAsync(
            eventType,
            new Dictionary<string, object?> { [EventDataFields.ContentRef] = contentRef },
            contentRef,
            bytes,
            CancellationToken.None);
    }
}
