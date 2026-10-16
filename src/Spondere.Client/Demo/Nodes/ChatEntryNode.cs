using System.Text;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Client.Demo.Nodes;

/// <summary>Emits the user's message to start a run.</summary>
/// <remarks>
/// Fires on a trigger and emits the user's message. The message comes from the trigger payload, or from the
/// value given at construction when no payload is supplied.
/// The system prompt and the model are config-surfaced inputs on the request builder, not outputs of this
/// node; the config profile supplies them.
/// </remarks>
public sealed class ChatEntryNode : INode
{
    /// <summary>The output port carrying the user's message.</summary>
    public static readonly OutputPort<UserMessage> UserMessagePort = new("user_message");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no free-form input.</value>
    public NodeDefaults? Defaults => null;

    private readonly string _userMessage;

    /// <summary>Creates the entry node.</summary>
    /// <param name="userMessage">The message to emit when the trigger supplies no payload.</param>
    public ChatEntryNode(string userMessage = "What is 2+2?")
    {
        _userMessage = userMessage;
    }

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares no input port, one output port, and no capability. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Spondere",
        Description: "Entry point that emits the user's message to start a run.",
        InputPorts: [],
        OutputPorts: [UserMessagePort.ToDescriptor()]);

    /// <summary>Emits the user's message and produces it on the output port.</summary>
    /// <returns>A completed result carrying the message on <see cref="UserMessagePort"/>. Never fails.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled before the node emits.</exception>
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

        return NodeResult.SetOutputPort(UserMessagePort, new UserMessage { Text = userMessage }).Complete();
    }
}
