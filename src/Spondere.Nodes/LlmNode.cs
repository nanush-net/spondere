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

// Built-in LLM node. Dogfoods the plugin API - references Abstractions only.
// Dispatch only (D-GE-063): takes a composed LlmInferenceRequest, dispatches
// inference, streams tokens through IContentStream, emits semantic events. It
// does not construct the request or handle config-surfaced inputs.
public sealed class LlmNode : INode
{
    public const string NodeType = "Spondere.LLM";

    public NodeDefaults? Defaults => null;

    public NodeDescriptor Descriptor { get; } = new(
        1,
        NodeType,
        Category: "Spondere",
        Description: "Dispatches an inference request and streams the response.",
        InputPorts:
        [
            new PortDescriptor("llm_inference_request", TypeNames.LlmInferenceRequest, PortDirection.Input),
        ],
        OutputPorts:
        [
            new PortDescriptor("llm_inference_response", TypeNames.LlmInferenceResponse, PortDirection.Output),
        ],
        Capabilities: [CapabilityNames.Inference, CapabilityNames.ContentStream]);

    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        LlmInferenceRequest request = (LlmInferenceRequest)context.Inputs["llm_inference_request"][0]!;

        IInferenceDispatcher? dispatcher = context.GetCapability<IInferenceDispatcher>();
        if (dispatcher is null)
            return NodeResult.Failed("Inference capability not available.");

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
            // Run aborted mid-inference: no completion event will carry the
            // partial content. Persist what streamed so it survives a restart.
            await EmitPartialContentAsync(context, contentStream);
            throw;
        }
        catch (Exception ex)
        {
            // Inference failed mid-stream: same - persist the partial content.
            await EmitPartialContentAsync(context, contentStream);
            return NodeResult.Failed($"Inference failed: {ex.Message}");
        }

        // Thinking traces arrive live via the "thinking" content channel. Emit the
        // final reasoning content as a semantic event so the projection can
        // finalize the trace (status Streaming -> Final, content_ref set).
        if (result.Reasoning is { Count: > 0 })
        {
            string reasoningText = result.Reasoning[0].Text ?? string.Empty;
            if (reasoningText.Length > 0)
            {
                byte[] reasoningBytes = Encoding.UTF8.GetBytes(reasoningText);
                string reasoningRef = ContentHasher.ComputeHash(reasoningBytes);

                await context.EventEmitter.EmitAsync(
                    SemanticEventTypes.ThinkingCompleted,
                    new { model = request.Model.ToString(), content_ref = reasoningRef },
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
            new { model = request.Model.ToString(), finish_reason = result.FinishReason, content_ref = contentRef },
            contentRef,
            responseBytes,
            cancellationToken);

        return NodeResult.Completed(new Dictionary<string, object?>
        {
            ["llm_inference_response"] = new LlmInferenceResponse { Text = responseText }
        });
    }

    // Persist whatever streamed to the response and thinking channels before an
    // abort or failure. The completion events never fire on these paths, so
    // without this the partial content has no content_ref and is lost on the
    // next projection rebuild. CancellationToken.None: a cancelled run token
    // must not block the events reporting the abort (mirrors the engine's
    // terminal-event emission, NodeExecutionWrapper).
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

    private static async Task EmitPartialAsync(INodeContext context, string eventType, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        string contentRef = ContentHasher.ComputeHash(bytes);

        await context.EventEmitter.EmitAsync(
            eventType,
            new { content_ref = contentRef },
            contentRef,
            bytes,
            CancellationToken.None);
    }
}
