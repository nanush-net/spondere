using System.Text;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Client.Demo.Nodes;

// Demo entry node for the LLM vertical slice. Fires on trigger.
// Outputs user_message (from trigger payload or constructor default).
// system_prompt and model are config-surfaced inputs on the request builder,
// not outputs from this node - they come from the config profile.
public sealed class ChatEntryNode : INode
{
    public const string NodeType = "Spondere.ChatEntry";

    public NodeDefaults? Defaults => null;

    private readonly string _userMessage;

    public ChatEntryNode(string userMessage = "What is 2+2?")
    {
        _userMessage = userMessage;
    }

    public NodeDescriptor Descriptor { get; } = new(
        1,
        NodeType,
        Category: "Spondere",
        Description: "Entry point that emits the user's message to start a run.",
        InputPorts: [],
        OutputPorts:
        [
            new PortDescriptor("user_message", TypeNames.UserMessage, PortDirection.Output),
        ]);

    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string userMessage = context.TriggerPayload as string ?? _userMessage;

        byte[] userMessageBytes = Encoding.UTF8.GetBytes(userMessage);
        string contentRef = ContentHasher.ComputeHash(userMessageBytes);

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.UserInputReceived,
            new { content_ref = contentRef },
            contentRef,
            userMessageBytes,
            cancellationToken);

        return NodeResult.Completed(new Dictionary<string, object?>
        {
            ["user_message"] = new UserMessage { Text = userMessage },
        });
    }
}