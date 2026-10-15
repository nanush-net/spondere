using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes;

// Request builder. Combines the LlmContext window with the
// config-surfaced inference inputs (model, system prompt, parameters) into an
// LlmInferenceRequest for the LLM node. A processing node: it transforms existing
// content, so it writes no content_ref to the Event Stream.
public sealed class RequestBuilderNode : INode
{
    public static readonly InputPort<LlmContext> Context = new("context");
    public static readonly InputPort<ModelRef> Model = new("model");
    public static readonly InputPort<SystemPrompt> SystemPrompt = new("system_prompt");
    public static readonly InputPort<InferenceParameters> Parameters = new("parameters");
    public static readonly OutputPort<LlmInferenceRequest> Request = new("request");

    public NodeDefaults? Defaults => null;

    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Spondere",
        Description: "Combines the LlmContext with model, system prompt and parameters into an LlmInferenceRequest.",
        InputPorts: [Context.ToDescriptor(), Model.ToDescriptor(), SystemPrompt.ToDescriptor(), Parameters.ToDescriptor()],
        OutputPorts: [Request.ToDescriptor()]);

    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .Get(Context, out LlmContext llmContext)
            .Get(Model, out ModelRef model)
            .Get(SystemPrompt, out SystemPrompt systemPrompt)
            .Get(Parameters, out InferenceParameters parameters);

        if (inputReader.Fail is { } fail) return fail;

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

        return NodeResult.SetOutputPort(Request, request).Complete();
    }
}
