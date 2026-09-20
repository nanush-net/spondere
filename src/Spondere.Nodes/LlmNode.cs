using System.Text;
using Spondere.Abstractions;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;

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
        string systemPrompt = (string)context.Inputs["system_prompt"][0]!;
        string userMessage = (string)context.Inputs["user_message"][0]!;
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
                    Content = [ContentPart.FromText(systemPrompt)]
                },
                new InferenceMessage
                {
                    Role = "user",
                    Content = [ContentPart.FromText(userMessage)]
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
            throw;
        }
        catch (Exception ex)
        {
            return NodeResult.Failed($"Inference failed: {ex.Message}");
        }

        string responseText = result.Content.Count > 0 ? result.Content[0].Text ?? string.Empty : string.Empty;
        byte[] responseBytes = Encoding.UTF8.GetBytes(responseText);
        string contentRef = ContentHasher.ComputeHash(responseBytes);

        await context.EventEmitter.EmitAsync(
            "Spondere.InferenceCompleted",
            new { model = modelRef.ToString(), finish_reason = result.FinishReason, content_ref = contentRef },
            contentRef,
            responseBytes,
            cancellationToken);

        return NodeResult.Completed(new Dictionary<string, object?>
        {
            ["response"] = responseText
        });
    }
}