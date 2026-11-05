using System.Text;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes;

public sealed class StringTriggerNode : INode
{
    public static readonly OutputPort<StringValue> StringOut = new("string",
        tooltip: "The text the trigger received as its payload");

    public static readonly ValueField<TriggerRef> Binding =
        new("binding", Default: new TriggerRef { PoolEntryId = "" });

    public NodeDescriptor Descriptor { get; } =
        new(
            NodeVersion: 1,
            Category: "Triggers",
            Description: "A trigger that receives a string as payload and output a StringValue",
            InputPorts:[],
            OutputPorts: [StringOut.ToDescriptor()],
            IsTrigger: true,
            ValueFields: [Binding.ToDescriptor()],
            EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.TriggerInputReceived)]
            );

    public NodeDefaults? Defaults => null;

    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        string stringText = context.TriggerPayload?.ToString() is { Length: > 0 } text
            ? text
            : string.Empty;

        StringValue stringValue = new() { Text = stringText };

        byte[] contentBytes = Encoding.UTF8.GetBytes(stringValue.Text);
        string contentRef = ContentHasher.ComputeHash(contentBytes);

        Dictionary<string, object?> eventData = new()
        {
            [EventDataFields.ContentRef] = contentRef,
        };

        if (context.TriggerKey is { } triggerKey)
            eventData[EventDataFields.TriggerKey] = triggerKey;

        await context.EventEmitter.EmitAsync(SemanticEventTypes.TriggerInputReceived, eventData, contentRef, contentBytes, cancellationToken);

        return NodeResult.SetOutputPort(StringOut, stringValue).Complete();
    }
}
