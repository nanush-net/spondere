using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes;

// Request builder (D-GE-062). Combines the LlmContext window with the
// config-surfaced inference inputs (model, system prompt, parameters) into an
// LlmInferenceRequest for the LLM node. A processing node: it transforms existing
// content, so it writes no content_ref to the Event Stream (D-ES-034).
public sealed class RequestBuilderNode : INode
{
    public const string NodeType = "Spondere.RequestBuilder";

    public NodeDescriptor Descriptor { get; } = new(
        1,
        NodeType,
        Category: "Spondere",
        Description: "Combines the LlmContext with model, system prompt and parameters into an LlmInferenceRequest.",
        InputPorts:
        [
            new PortDescriptor("context", TypeNames.LlmContext, PortDirection.Input),
            new PortDescriptor("model", TypeNames.ModelRef, PortDirection.Input),
            new PortDescriptor("system_prompt", TypeNames.SystemPrompt, PortDirection.Input),
            new PortDescriptor("parameters", TypeNames.InferenceParameters, PortDirection.Input),
        ],
        OutputPorts:
        [
            new PortDescriptor("request", TypeNames.LlmInferenceRequest, PortDirection.Output),
        ]);

    public NodeDefaults? Defaults => null;

    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!TryReadInput(context, "context", out LlmContext llmContext))
            return Task.FromResult(NodeResult.Failed("Missing required input 'context'."));

        if (!TryReadInput(context, "model", out ModelRef model))
            return Task.FromResult(NodeResult.Failed("Missing required input 'model'."));

        if (!TryReadInput(context, "system_prompt", out SystemPrompt systemPrompt))
            return Task.FromResult(NodeResult.Failed("Missing required input 'system_prompt'."));

        if (!TryReadInput(context, "parameters", out InferenceParameters parameters))
            return Task.FromResult(NodeResult.Failed("Missing required input 'parameters'."));

        LlmInferenceRequest request = new()
        {
            Model = model,
            // placeholder: inline for alpha. Becomes a content_ref resolved before
            // the adapter (a request-builder concern), when the stream-state
            // workstream lands.
            SystemPrompt = systemPrompt.Text,
            Parameters = parameters,
            LlmContext = llmContext
        };

        return Task.FromResult(NodeResult.Completed(new Dictionary<string, object?>
        {
            ["request"] = request
        }));
    }

    // Reads one input's first value, typed. Ports deliver one value per fire; the
    // list is the buffer collection for convergence and these inputs are not
    // convergent. False when the input is absent or holds no value.
    private static bool TryReadInput<T>(INodeContext context, string portName, out T value) where T : class
    {
        if (context.Inputs.TryGetValue(portName, out IReadOnlyList<object?>? values)
            && values.Count > 0
            && values[0] is T typed)
        {
            value = typed;
            return true;
        }

        value = null!;
        return false;
    }
}
