using System.Text;
using System.Text.Json;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes;

/// <summary>Parses a trigger payload that carries a string.</summary>
/// <remarks>
/// The parser for a projection input that sends text: the payload's data is the text the user sent. The
/// parse records the text as the run's entry content and emits it on the string port.
/// </remarks>
public sealed class StringPayloadParserNode : PayloadParserNode<StringValue>
{
    /// <summary>The output port carrying the parsed string.</summary>
    public static readonly OutputPort<StringValue> StringOutput = new("string");

    /// <summary>The reason reported when the payload's data is not a string.</summary>
    protected override string ParseFailureReason => "Payload data is not a string.";

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port and one output port. Declares no capability. Never null.</value>
    public override NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Spondere",
        Description: "Parses a trigger payload that carries a string.",
        InputPorts: [PayloadInput.ToDescriptor()],
        OutputPorts: [StringOutput.ToDescriptor()]);

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no free-form input.</value>
    public override NodeDefaults? Defaults => null;

    /// <summary>Reads the text out of the payload.</summary>
    /// <remarks>The payload's data is a string when the trigger fired in process, and a JSON string when it arrived deserialized.</remarks>
    /// <param name="payload">The payload to parse.</param>
    /// <returns>The parsed string, or null when the payload's data is not a string.</returns>
    protected override StringValue? ParsePayload(Payload payload)
    {
        string? text = payload.Data switch
        {
            string direct => direct,
            JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
            _ => null
        };

        return text is null ? null : new StringValue { Text = text };
    }

    /// <summary>Records the string as the run's entry content.</summary>
    /// <param name="context">The node's execution context.</param>
    /// <param name="parsed">The parsed string.</param>
    /// <param name="cancellationToken">Cancels the recording.</param>
    /// <returns>A task that completes when the event is appended.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    protected override async Task SaveContentAsync(
        INodeContext context,
        StringValue parsed,
        CancellationToken cancellationToken)
    {
        byte[] contentBytes = Encoding.UTF8.GetBytes(parsed.Text);
        string contentRef = ContentHasher.ComputeHash(contentBytes);

        Dictionary<string, object?> eventData = new()
        {
            [EventDataFields.ContentRef] = contentRef,
        };

        if (context.TriggerKey is { } triggerKey)
            eventData[EventDataFields.TriggerKey] = triggerKey;

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.TriggerInputReceived,
            eventData,
            contentRef,
            contentBytes,
            cancellationToken);
    }

    /// <summary>Sets the parsed string on the string port.</summary>
    /// <param name="parsed">The parsed string.</param>
    /// <returns>A completed result carrying the string on <see cref="StringOutput"/>. Never null.</returns>
    protected override NodeResult StampParsed(StringValue parsed) =>
        NodeResult.SetOutputPort(StringOutput, parsed).Complete();
}
