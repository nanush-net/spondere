using System.Text.Json;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Capabilities.ToolCalls;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes;

/// <summary>Reads a text file through the read_text_file tool and emits its contents.</summary>
/// <remarks>
/// The path comes from a pool-resolved file path reference in the node's value field. The read goes through
/// the tool gate like any other tool call, so the gate's policy decides whether the read runs.
/// </remarks>
public sealed class FileReader : INode
{
    /// <summary>The input port that activates the node.</summary>
    public static readonly InputPort<ActivationSignal> Activation = new("activation",
        required: false, tooltip: "The activation that makes the node read the file");

    /// <summary>The value field carrying the file path reference.</summary>
    /// <value>Defaults to an empty reference. A profile value overrides the default.</value>
    public static readonly ValueField<FilePathRef> Path = new("path", Default: new FilePathRef { PoolEntryId = "" });

    /// <summary>The output port carrying the file's contents.</summary>
    public static readonly OutputPort<StringValue> Text = new("text",
        tooltip: "The file's contents as text");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The path lives in the node's value field.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port, one output port, one value field, and the tool execution capability. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Spondere",
        Description: "Reads a text file through the read_text_file tool and emits its contents.",
        InputPorts: [Activation.ToDescriptor()],
        OutputPorts: [Text.ToDescriptor()],
        ValueFields: [Path.ToDescriptor()],
        Capabilities: Capability.Use<IToolExecution>());

    /// <summary>Reads the referenced file and emits its contents on the output port.</summary>
    /// <remarks>A gate denial is an expected failure and comes back as a failed result, not an exception.</remarks>
    /// <param name="context">The node's execution context. Carries the value field's resolved value and the tool execution capability.</param>
    /// <param name="cancellationToken">Cancels the run. Signalled when the run is stopped.</param>
    /// <returns>A completed result carrying the file's contents on <see cref="Text"/>, or a failed result when the tool gate denies the call or the read fails.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled before the node emits.</exception>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        FilePathRef path = (FilePathRef)context.ValueFields[Path.Name];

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

        if (callResult.Outcome != ToolCallOutcome.Succeeded)
            return NodeResult.Fail(callResult.ToolCallResult);

        return NodeResult.SetOutputPort(Text, new StringValue { Text = callResult.ToolCallResult }).Complete();
    }
}
