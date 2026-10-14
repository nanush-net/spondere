using System.Text;
using System.Text.Json;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes;

// Chat extractor (D-GE-062). Maps the conversation's content-bearing events onto
// the conventional item types the adapter understands: user_input,
// assistant_response, thinking. Reads the Event Stream; ignores the activation
// port's content. Tool call/result extraction is dormant - no tool nodes exist.
public sealed class ChatExtractor : ExtractorBase
{
    public const string NodeType = "Spondere.ChatExtractor";

    public override NodeDescriptor Descriptor { get; } = new(
        1,
        NodeType,
        Category: "Spondere",
        Description: "Reads the Event Stream and produces the LlmContext window.",
        InputPorts:
        [
            new PortDescriptor("activation", TypeNames.ActivationSignal, PortDirection.Input),
            new PortDescriptor("include_thinking", TypeNames.BoolFlag, PortDirection.Input, Required: false),
            new PortDescriptor("include_tool_calls", TypeNames.BoolFlag, PortDirection.Input, Required: false),
        ],
        OutputPorts:
        [
            new PortDescriptor("context", TypeNames.LlmContext, PortDirection.Output),
        ],
        Capabilities: [CapabilityNames.StreamAccess]);

    // Opt-out: a flag left unset keeps its item type (D-GE-058 node defaults).
    public override NodeDefaults? Defaults { get; } = new()
    {
        Values = new Dictionary<string, JsonElement>
        {
            ["include_thinking"] = JsonSerializer.SerializeToElement(true),
            ["include_tool_calls"] = JsonSerializer.SerializeToElement(true)
        }
    };

    protected override EventFilter ContextFilter(INodeContext context)
    {
        List<string> eventTypes =
        [
            SemanticEventTypes.UserInputReceived,
            SemanticEventTypes.InferenceCompleted,
            SemanticEventTypes.InferencePartial
        ];

        if (ReadFlag(context, "include_thinking"))
        {
            eventTypes.Add(SemanticEventTypes.ThinkingCompleted);
            eventTypes.Add(SemanticEventTypes.ThinkingPartial);
        }

        if (ReadFlag(context, "include_tool_calls"))
        {
            eventTypes.Add(SemanticEventTypes.ToolCallRequested);
            eventTypes.Add(SemanticEventTypes.ToolCallCompleted);
        }

        return new EventFilter { EventTypes = eventTypes };
    }

    // Chat item types are all text. Binary item types (image/audio/video, from a
    // future extractor) resolve to ContentPart.Bytes + MediaType instead of Text;
    // no binary content producer exists yet.
    protected override LlmContextItem? MapItem(EventEnvelope envelope, string contentRef, ReadOnlyMemory<byte> content)
    {
        string? itemType = ItemTypeFor(envelope.Type);
        if (itemType is null)
            return null;

        return new LlmContextItem
        {
            Type = itemType,
            Seq = (int)(envelope.Seq ?? 0),
            Content = [new ContentPart
            {
                Type = "text",
                Text = Encoding.UTF8.GetString(content.Span),
                ContentRef = contentRef
            }],
            LoopIteration = InnermostIteration(envelope.LoopContext)
        };
    }

    // The conventional item type for a content-bearing event type, or null when
    // the event contributes nothing to the context window. Tool call/result
    // mapping is dormant until tool nodes exist.
    private static string? ItemTypeFor(string eventType) => eventType switch
    {
        SemanticEventTypes.UserInputReceived => LlmContextItemTypes.UserInput,

        SemanticEventTypes.InferenceCompleted or SemanticEventTypes.InferencePartial => LlmContextItemTypes.AssistantResponse,

        SemanticEventTypes.ThinkingCompleted or SemanticEventTypes.ThinkingPartial => LlmContextItemTypes.Thinking,

        SemanticEventTypes.ToolCallRequested => LlmContextItemTypes.ToolCall,

        SemanticEventTypes.ToolCallCompleted => LlmContextItemTypes.ToolResult,

        _ => null
    };

    // Config-surfaced flag: the resolved value when present, else the node
    // default (D-GE-058 - node defaults are the node's own fallback, not part of
    // the resolver chain).
    private bool ReadFlag(INodeContext context, string name)
    {
        if (context.Inputs.TryGetValue(name, out IReadOnlyList<object?>? values)
            && values.Count > 0
            && values[0] is BoolFlag flag)
            return flag.Value;

        return Defaults!.Values[name].GetBoolean();
    }
}
