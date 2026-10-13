using System.Text;
using Spondere.Abstractions;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes;

// Built-in LLM node. Dogfoods the plugin API - references Abstractions only.
// Takes system prompt + user message + model ref, dispatches inference,
// streams tokens through IContentStream, emits semantic events.
public sealed class LlmNode : INode
{
    public const string NodeType = "Spondere.LLM";

    public NodeDefaults? Defaults => null;

    public NodeDescriptor Descriptor { get; } = new(
        NodeType,
        Category: "Spondere",
        Description: "Sends a system prompt and user message to a model and streams the response.",
        InputPorts:
        [
            new PortDescriptor("system_prompt", "Spondere.SystemPrompt", PortDirection.Input),
            new PortDescriptor("user_message", "Spondere.UserMessage", PortDirection.Input),
            new PortDescriptor("model", "Spondere.ModelRef", PortDirection.Input),
        ],
        OutputPorts:
        [
            new PortDescriptor("response", "Spondere.LLMResponse", PortDirection.Output),
        ],
        Capabilities: [CapabilityNames.Inference, CapabilityNames.ContentStream]);

    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        SystemPrompt systemPrompt = (SystemPrompt)context.Inputs["system_prompt"][0]!;
        UserMessage userMessage = (UserMessage)context.Inputs["user_message"][0]!;
        ModelRef modelRef = (ModelRef)context.Inputs["model"][0]!;

        IInferenceDispatcher? dispatcher = context.GetCapability<IInferenceDispatcher>();
        if (dispatcher is null)
            return NodeResult.Failed("Inference capability not available.");

        IContentStream? contentStream = context.GetCapability<IContentStream>();

        InferenceRequest request = new()
        {
            Model = modelRef,
            Messages =
            [
                new InferenceMessage
                {
                    Role = "system",
                    Content = [ContentPart.FromText(systemPrompt.Text)]
                },
                new InferenceMessage
                {
                    Role = "user",
                    Content = [ContentPart.FromText(userMessage.Text)]
                }
            ]
        };

        await context.EventEmitter.EmitAsync(
            "Spondere.InferenceStarted",
            new { model = modelRef.ToString() },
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

        string responseText = result.Content.Count > 0 ? result.Content[0].Text ?? string.Empty : string.Empty;
        byte[] responseBytes = Encoding.UTF8.GetBytes(responseText);
        string contentRef = ContentHasher.ComputeHash(responseBytes);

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
                    "Spondere.ThinkingCompleted",
                    new { model = modelRef.ToString(), content_ref = reasoningRef },
                    reasoningRef,
                    reasoningBytes,
                    cancellationToken);
            }
        }

        await context.EventEmitter.EmitAsync(
            "Spondere.InferenceCompleted",
            new { model = modelRef.ToString(), finish_reason = result.FinishReason, content_ref = contentRef },
            contentRef,
            responseBytes,
            cancellationToken);

        return NodeResult.Completed(new Dictionary<string, object?>
        {
            ["response"] = new LLMResponse { Text = responseText }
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
            await EmitPartialAsync(context, "Spondere.InferencePartial", response);

        string thinking = contentStream.GetChannel("thinking").Content;
        if (thinking.Length > 0)
            await EmitPartialAsync(context, "Spondere.ThinkingPartial", thinking);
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
