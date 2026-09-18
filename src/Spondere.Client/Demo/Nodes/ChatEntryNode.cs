using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;

namespace Spondere.Client.Demo.Nodes;

// Demo entry node for the LLM vertical slice. Fires on trigger. Outputs
// system_prompt (constant), user_message (from trigger payload or constant),
// model (ModelRef from env var, pool prefix via constructor).
public sealed class ChatEntryNode : INode
{
    public const string NodeType = "Spondere.Demo.ChatEntry";

    private readonly string _poolPrefix;
    private readonly string _systemPrompt;
    private readonly string _userMessage;

    public ChatEntryNode(string poolPrefix, string systemPrompt, string userMessage)
    {
        _poolPrefix = poolPrefix;
        _systemPrompt = systemPrompt;
        _userMessage = userMessage;
    }

    public NodeDescriptor Descriptor { get; } = new(
        NodeType,
        InputPorts: [],
        OutputPorts:
        [
            new PortDescriptor("system_prompt", "Spondere.SystemPrompt", PortDirection.Output),
            new PortDescriptor("user_message", "Spondere.UserMessage", PortDirection.Output),
            new PortDescriptor("model", "Spondere.ModelRef", PortDirection.Output),
        ]);

    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string userMessage = context.TriggerPayload as string ?? _userMessage;

        string modelId = Environment.GetEnvironmentVariable("SpondereModel") ?? "llama3.1";
        ModelRef modelRef = new() { Pool = _poolPrefix, ModelId = modelId };

        return Task.FromResult(NodeResult.Completed(new Dictionary<string, object?>
        {
            ["system_prompt"] = _systemPrompt,
            ["user_message"] = userMessage,
            ["model"] = modelRef,
        }));
    }
}