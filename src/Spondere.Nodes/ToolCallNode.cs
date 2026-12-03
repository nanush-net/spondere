using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.ToolCalls;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Tools;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes;

public sealed class ToolCallNode : INode
{
    public static readonly InputPort<InferenceResult> InferenceResult = new ("inference_result", tooltip: "The inference result the node needs in order to parse and dispatch tool calls");
    public static readonly OutputPort<BoolFlag> HasToolCalls = new ("has_tool_calls", tooltip: "Output `true` when the inference result contains a tool call");

    public NodeDescriptor Descriptor { get; } =
        new(
            NodeVersion: 1,
            Category: "Spondere",
            Description: "Tool calling node, parses and pass tool calls to the gate for execution",
            InputPorts: [InferenceResult.ToDescriptor()],
            OutputPorts: [HasToolCalls.ToDescriptor()],
            EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.ToolCallCompleted)],
            Capabilities: Capability.Use<IRunControl, IToolExecution>()
        );

    public NodeDefaults? Defaults => null;

    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        var reader = this.ReadInputs(context)
            .GetFirst(InferenceResult, out InferenceResult inferenceResult);

        if (reader.Fail is { } fail)
            return fail;

        IRunControl? runControl = context.GetCapability<IRunControl>();
        if (runControl == null) return NodeResult.Fail("Could not get the `Run Control` capability");

        IToolExecution? toolExecutionGate = context.GetCapability<IToolExecution>();
        if (toolExecutionGate == null) return NodeResult.Fail("Could not get the `Tool Execution Gate` capability");

        var toolCallRequests = inferenceResult.Parts.Where(p => p.Kind == InferencePartKind.ToolCall).Cast<ToolCall>().ToList();

        bool hasCalls = toolCallRequests.Count > 0;

        foreach (var toolCallRequest in toolCallRequests)
        {
            ToolCallGateRequest gateRequest = new ()
            {
                ToolName = toolCallRequest.Name,
                Arguments = toolCallRequest.Arguments,
                StreamId = context.StreamId
            };

            ToolCallGateResult callResult =
                await toolExecutionGate.RequestToolCallAsync(gateRequest, context.EventEmitter, cancellationToken);

            List<ContentEntry> entries = ToContentEntries(callResult.ToolCallResult);

            await context.EventEmitter.EmitAsync(
                SemanticEventTypes.ToolCallCompleted,
                new Dictionary<string, object?>
                {
                    [EventDataFields.Outcome] = callResult.Outcome,
                    [EventDataFields.ToolCallId] = toolCallRequest.Id,
                    [EventDataFields.ToolName] = toolCallRequest.Name
                },
                entries.Count > 0 ? entries : null,
                cancellationToken);

            if (callResult.Outcome == ToolCallOutcome.EndRun)
            {
                hasCalls = false;
                runControl.Stop("User requested end of turn at a tool call gate approval.");
            }
        }

        return NodeResult.SetOutputPort(HasToolCalls, new BoolFlag { Value = hasCalls }).Complete();
    }

    /// <summary>Converts tool result content parts into content entries for emission.</summary>
    /// <remarks>Text parts become text entries; binary parts become binary entries carrying their bytes. A binary part without bytes is a defect in the tool and throws.</remarks>
    private static List<ContentEntry> ToContentEntries(IReadOnlyList<ToolResultContent> parts)
    {
        List<ContentEntry> entries = new(parts.Count);
        foreach (ToolResultContent part in parts)
        {
            if (part.MediaType == MediaType.Text)
                entries.Add(ContentEntry.FromText(part.Text ?? string.Empty));
            else
                entries.Add(ContentEntry.FromBinary(
                    part.MediaType,
                    part.FileFormat ?? "bin",
                    part.Bytes ?? throw new InvalidOperationException("A binary tool result part carries no bytes.")));
        }

        return entries;
    }
}
