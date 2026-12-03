using System.Text.Json;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Capabilities.ToolCalls;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Tools;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes;

/// <summary>Reads a text file through the read_text_file tool and emits its contents.</summary>
/// <remarks>
/// The path comes from a pool-resolved file path reference in the node's value field. The read goes through
/// the tool gate like any other tool call, so the gate's policy decides whether the read runs.
/// When no file path resolves - no pool entry configured, or the reference did not resolve - the node fails,
/// or, when <see cref="DeliverEmpty"/> is checked, emits an empty string instead, so a graph can treat the
/// file as optional.
/// </remarks>
public sealed class FileReader : INode
{
    /// <summary>The input port that activates the node.</summary>
    public static readonly InputPort<ActivationSignal> Activation = new("activation",
        tooltip: "The activation that makes the node read the file");

    /// <summary>The value field carrying the file path reference.</summary>
    /// <value>Defaults to an empty reference. A profile value overrides the default.</value>
    public static readonly ValueField<FilePathRef> Path = new("path", Default: new FilePathRef { PoolEntryId = "" });

    /// <summary>Whether the node emits an empty string instead of failing when no file path resolves.</summary>
    /// <value>Defaults to false. A profile value or graph value overrides the default.</value>
    public static readonly ValueField<BoolFlag> DeliverEmpty = new("deliver_empty", Default: new BoolFlag { Value = false });

    /// <summary>The output port carrying the file's contents.</summary>
    public static readonly OutputPort<StringValue> Text = new("text",
        tooltip: "The file's contents as text, or an empty string when no file path resolves and deliver_empty is set");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The path lives in the node's value field.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port, one output port, two value fields, and the tool execution capability. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Spondere",
        Description: "Reads a text file through the read_text_file tool and emits its contents.",
        InputPorts: [Activation.ToDescriptor()],
        OutputPorts: [Text.ToDescriptor()],
        ValueFields: [Path.ToDescriptor(), DeliverEmpty.ToDescriptor()],
        Capabilities: Capability.Use<IToolExecution>());

    /// <summary>Reads the referenced file and emits its contents on the output port.</summary>
    /// <remarks>A gate denial is an expected failure and comes back as a failed result, not an exception.</remarks>
    /// <param name="context">The node's execution context. Carries the value fields' resolved values and the tool execution capability.</param>
    /// <param name="cancellationToken">Cancels the run. Signalled when the run is stopped.</param>
    /// <returns>A completed result carrying the file's contents on <see cref="Text"/> when the read succeeds, an empty string when no file path resolves and <see cref="DeliverEmpty"/> is set, or a failed result otherwise.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled before the node emits.</exception>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        FilePathRef? path = (FilePathRef?)context.ValueFields[Path.Name];

        if (path == null || string.IsNullOrEmpty(path.Path) || string.IsNullOrWhiteSpace(path.Path))
        {
            BoolFlag deliverEmpty = (BoolFlag)context.ValueFields[DeliverEmpty.Name];
            if (deliverEmpty.Value)
                return NodeResult.SetOutputPort(Text, new StringValue { Text = "" }).Complete();

            return NodeResult.Fail("No file path assigned to the file reader.");
        }

        IToolExecution? toolExecution = context.GetCapability<IToolExecution>();
        if (toolExecution == null) return NodeResult.Fail("Could not get the `Tool Execution Gate` capability");

        ToolCallGateRequest gateRequest = new()
        {
            ToolName = "read_text_file",
            Arguments = JsonSerializer.Serialize(new Dictionary<string, object?> { ["path"] = path.Path }, SpondereJson.Options),
            StreamId = context.StreamId
        };

        ToolCallGateResult callResult =
            await toolExecution.RequestToolCallAsync(gateRequest, context.EventEmitter, cancellationToken);

        string flattened = FlattenText(callResult.ToolCallResult);

        if (callResult.Outcome != ToolCallOutcome.Succeeded)
            return NodeResult.Fail(flattened);

        return NodeResult.SetOutputPort(Text, new StringValue { Text = flattened }).Complete();
    }

    /// <summary>Flattens the text parts of a tool result into one string. Binary parts carry no text and are skipped.</summary>
    private static string FlattenText(IReadOnlyList<ContentPayload> parts) =>
        string.Join("\n", parts.Where(part => part.Text is not null).Select(part => part.Text));
}
