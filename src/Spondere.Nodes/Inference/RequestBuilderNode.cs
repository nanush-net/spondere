using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Tools;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.Inference;

/// <summary>Combines the context window with the inference inputs into a request.</summary>
/// <remarks>
/// Takes the context window and the config-surfaced inputs for model, endpoint, system prompt, parameters,
/// and tool choice, and produces the request the inference node dispatches.
/// A processing node: it transforms content that already exists, so it writes no content to the Event
/// Stream and emits no event.
/// </remarks>
public sealed class RequestBuilderNode : INode
{
    /// <summary>The input port carrying the context window.</summary>
    public static readonly InputPort<LlmContext> Context = new("context",
        tooltip: "The conversation's Llm Context window, built by the Chat Extractor Node");

    /// <summary>The input port carrying the model to invoke.</summary>
    public static readonly InputPort<ModelRef> Model = new("model",
        tooltip: "The model the request is dispatched to, resolved from the model pool");

    /// <summary>The input port carrying the endpoint the request travels through.</summary>
    public static readonly InputPort<EndpointRef> Endpoint = new("endpoint",
        tooltip: "The endpoint the request is dispatched through, resolved from the endpoint pool");

    /// <summary>The input port carrying the system prompt.</summary>
    public static readonly InputPort<SystemPrompt> SystemPrompt = new("system_prompt",
        tooltip: "The system prompt carried inline on the request");

    /// <summary>The input port carrying the sampling parameters.</summary>
    public static readonly InputPort<InferenceParameters> Parameters = new("parameters",
        tooltip: "The sampling parameters the request is dispatched with");

    /// <summary>The input port carrying the tool choice for the dispatched request.</summary>
    public static readonly InputPort<ToolChoice> ToolChoice = new("tool_choice",
        required: false,
        tooltip: "\"auto\" lets the model decide whether to call a tool; \"none\" forbids tool calls. When unset, the provider default applies");

    /// <summary>The output port carrying the composed request.</summary>
    public static readonly OutputPort<LlmInferenceRequest> Request = new("request",
        tooltip: "The composed request, ready for the Llm Node to dispatch");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no free-form inputs; its inputs arrive on its ports. An unset tool_choice leaves the provider default.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares six input ports, one output port, and the tool list provider capability. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Inference",
        Description: "Combines the LlmContext with model, endpoint, system prompt, parameters and tool choice into an LlmInferenceRequest.",
        InputPorts: [Context.ToDescriptor(), Model.ToDescriptor(), Endpoint.ToDescriptor(), SystemPrompt.ToDescriptor(), Parameters.ToDescriptor(), ToolChoice.ToDescriptor()],
        OutputPorts: [Request.ToDescriptor()],
        Capabilities: Capability.Use<IToolListProvider>());

    /// <summary>Composes the request from the node's inputs.</summary>
    /// <remarks>
    /// The system prompt is carried inline on the request. Resolving it to a content reference before the
    /// adapter is not built yet.
    /// </remarks>
    /// <returns>A completed result carrying the request on <see cref="Request"/>, or a failed result when a required input is missing.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled before the node composes the request.</exception>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(Context, out LlmContext llmContext)
            .GetFirst(Model, out ModelRef model)
            .GetFirst(Endpoint, out EndpointRef endpoint)
            .GetFirst(SystemPrompt, out SystemPrompt systemPrompt)
            .GetFirst(Parameters, out InferenceParameters parameters)
            .GetFirst(ToolChoice, out ToolChoice? toolChoice);

        if (inputReader.Fail is { } fail) return fail;

        IToolListProvider? toolListProvider = context.GetCapability<IToolListProvider>();
        if (toolListProvider is null) return NodeResult.Fail("Unable to get tool list provider.");

        IReadOnlyList<ToolDescriptor>? tools = await toolListProvider.GetToolListAsync(cancellationToken);

        LlmInferenceRequest request = new()
        {
            Model = model,
            Endpoint = endpoint,
            SystemPrompt = systemPrompt.Text,
            Parameters = parameters,
            LlmContext = llmContext,
            Tools = tools,
            ToolChoice = toolChoice
        };

        return NodeResult.SetOutputPort(Request, request).Complete();
    }
}
