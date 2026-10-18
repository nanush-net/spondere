using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Client.Demo.Nodes;

/// <summary>Carries the user's message into the conversation.</summary>
/// <remarks>
/// A processing node: the message arrives already parsed on its input port and the node emits it onward.
/// Recording the message as the run's entry content belongs to the payload parser that produced it, so this
/// node emits no event and writes no content.
/// The system prompt and the model are config-surfaced inputs on the request builder, not outputs of this
/// node; the config profile supplies them.
/// </remarks>
public sealed class ChatEntryNode : INode
{
    /// <summary>The input port carrying the parsed user message.</summary>
    public static readonly InputPort<StringValue> MessageInput = new("string");

    /// <summary>The output port carrying the user's message.</summary>
    public static readonly OutputPort<UserMessage> UserMessagePort = new("user_message");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no free-form input.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port, one output port, and no capability. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Spondere",
        Description: "Carries the user's message into the conversation.",
        InputPorts: [MessageInput.ToDescriptor()],
        OutputPorts: [UserMessagePort.ToDescriptor()]);

    /// <summary>Emits the message it received on the output port.</summary>
    /// <returns>A completed result carrying the message on <see cref="UserMessagePort"/>, or a failed result when the message did not arrive.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled before the node emits.</exception>
    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var inputReader = this.ReadInputs(context)
            .Get(MessageInput, out StringValue text);

        if (inputReader.Fail is { } fail) return Task.FromResult(fail);

        UserMessage message = new() { Text = text.Text };

        return Task.FromResult(NodeResult.SetOutputPort(UserMessagePort, message).Complete());
    }
}
