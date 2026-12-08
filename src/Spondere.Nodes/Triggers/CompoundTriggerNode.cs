using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.Triggers;

/// <summary>A trigger that receives a message and its attachments as one event.</summary>
/// <remarks>
/// The payload arrives resolved: message text plus already-decoded attachment content. A plain string payload is
/// accepted as the message text with no attachments. The node builds one content entry per part — the message text
/// first, then one entry per attachment in order — and emits them on
/// <see cref="SemanticEventTypes.TriggerInputReceived"/>. The attachments travel on the event's content, not on
/// the output port; the port carries the message text.
/// The payload is built at the intake boundary, so this node reads no files.
/// </remarks>
public sealed class CompoundTriggerNode : INode
{
    /// <summary>The value field naming the trigger definition the node answers to.</summary>
    public static readonly ValueField<TriggerRef> Binding =
        new("binding", Default: new TriggerRef { PoolEntryId = "" });

    /// <summary>The message text the trigger received.</summary>
    public static readonly OutputPort<StringValue> StringOut = new("string",
        tooltip: "The message text the trigger received");

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares no input port, one output port, the trigger mark, one value field, and the trigger-input event on its surface. Never null.</value>
    public NodeDescriptor Descriptor { get; } =
        new(
            NodeVersion: 1,
            Category: "Triggers",
            Description: "A trigger that receives a message with content attachments and emits them as one event",
            InputPorts: [],
            OutputPorts: [StringOut.ToDescriptor()],
            IsTrigger: true,
            ValueFields: [Binding.ToDescriptor()],
            EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.TriggerInputReceived)]);

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node's default lives on the value field.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>Emits the message and its attachments as one multi-part event.</summary>
    /// <remarks>
    /// A plain string payload is treated as the message text with no attachments.
    /// Emits no text entry when the message text is empty; attachments still emit.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the compound payload the intake boundary built, or a plain string message.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the message text on <see cref="StringOut"/>, or a failed result when the payload is missing, of an unsupported type, or carries neither text nor attachments.</returns>
    /// <exception cref="InvalidOperationException">An attachment payload carries no text for a text media type, or no bytes for a binary media type.</exception>
    /// <exception cref="OperationCanceledException">The run is cancelled before the node emits.</exception>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        CompoundTriggerPayload payload;
        if (context.TriggerPayload is CompoundTriggerPayload compound)
        {
            payload = compound;
        }
        else if (context.TriggerPayload is string message)
        {
            payload = new CompoundTriggerPayload
            {
                MessageText = string.IsNullOrWhiteSpace(message) ? null : message,
                Attachments = [],
            };
        }
        else
        {
            return NodeResult.Fail("The compound trigger requires a compound payload.");
        }

        List<ContentEntry> entries = [];

        if (!string.IsNullOrEmpty(payload.MessageText))
            entries.Add(ContentEntry.FromText(payload.MessageText));

        foreach (ContentPayload attachment in payload.Attachments)
            entries.Add(ContentEntry.FromPayload(attachment));

        if (entries.Count == 0)
            return NodeResult.Fail("The compound trigger payload carries neither message text nor attachments.");

        Dictionary<string, object?> eventData = new();

        if (context.TriggerKey is { } triggerKey)
            eventData[EventDataFields.TriggerKey] = triggerKey;

        await context.EventEmitter.EmitAsync(SemanticEventTypes.TriggerInputReceived, eventData, entries, cancellationToken);

        return NodeResult.SetOutputPort(StringOut, new StringValue { Text = payload.MessageText ?? string.Empty }).Complete();
    }
}
