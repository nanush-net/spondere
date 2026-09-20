using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;

namespace Spondere.Client.Demo.Nodes;

// Demo entry node for the LLM vertical slice. Fires on trigger.
// Outputs user_message (from trigger payload or constructor default).
// system_prompt and model are config-surfaced inputs on LlmNode,
// not outputs from this node - they come from the config profile.
public sealed class ChatEntryNode : INode
{
    public const string NodeType = "Spondere.Demo.ChatEntry";

    public NodeDefaults? Defaults => null;

    private readonly string _userMessage;

    public ChatEntryNode(string userMessage = "What is 2+2?")
    {
        _userMessage = userMessage;
    }

    public NodeDescriptor Descriptor { get; } = new(
        NodeType,
        InputPorts: [],
        OutputPorts:
        [
            new PortDescriptor("user_message", "Spondere.UserMessage", PortDirection.Output),
        ]);

    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string userMessage = context.TriggerPayload as string ?? _userMessage;

        return Task.FromResult(NodeResult.Completed(new Dictionary<string, object?>
        {
            ["user_message"] = userMessage,
        }));
    }
}