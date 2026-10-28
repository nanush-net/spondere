using System.Globalization;
using System.Text;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes;

/// <summary>Writes a named, typed value to the Event Stream and continues the chain.</summary>
/// <remarks>
/// The value input gates the node: it fires on value arrival alone, with no activation input. The node emits the
/// value as a content-bearing <see cref="SemanticEventTypes.VariableWritten"/> event and passes one activation on
/// to the chain.
/// Variables are scoped per stream and resolve last-write-wins: the latest write of a name is the value, so a
/// second writer to one name is legal and a reader sees whichever write landed last.
/// A subclass supplies the value's type, its port, and its encoding.
/// </remarks>
public abstract class WriteVariableBase : INode
{
    /// <summary>The output port that continues the chain.</summary>
    public static readonly OutputPort<ActivationSignal> Activation = new("activation",
        tooltip: "The activation that continues the chain once the variable is written");

    /// <summary>The value field carrying the variable's name.</summary>
    /// <value>Defaults to an empty name, which fails the node when it reaches execution.</value>
    public static readonly ValueField<VariableName> Name = new("name", Default: new VariableName());

    /// <summary>The node's descriptor.</summary>
    /// <value>Supplied by the subclass. Never null.</value>
    public abstract NodeDescriptor Descriptor { get; }

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node's name arrives on its value field.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>Emits the value as a variable-written event and continues the chain.</summary>
    /// <remarks>
    /// The event carries the variable name and the value's content reference, and the content is stored under
    /// that reference. The node emits no other event; the engine's wrapper emits the node's start and
    /// completion events.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the value on its input port and the name on its value field.</param>
    /// <param name="cancellationToken">Cancels the run. Signalled when the run is stopped.</param>
    /// <returns>A completed result carrying one activation on <see cref="Activation"/>, or a failed result when the variable name is empty or the value cannot be read or encoded.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled before the event is appended.</exception>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        VariableName variable = ReadVariable(context);
        if (variable.VariableId.Length == 0)
            return NodeResult.Fail("The write variable references no variable; pick one on the node's name field.");

        if (TryEncodeValue(context, out byte[] content) is { } fail)
            return fail;

        string contentRef = ContentHasher.ComputeHash(content);

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.VariableWritten,
            new Dictionary<string, object?>
            {
                [EventDataFields.VariableId] = variable.VariableId,
                [EventDataFields.VariableName] = variable.Text,
                [EventDataFields.ContentRef] = contentRef,
            },
            contentRef,
            content,
            cancellationToken);

        return NodeResult.SetOutputPort(Activation, new ActivationSignal()).Complete();
    }

    /// <summary>Encodes the value the node received on its typed port.</summary>
    /// <remarks>The encoding is the subclass's own, so the bytes a reader decodes are the bytes its own writer produced.</remarks>
    /// <param name="context">The node's execution context. Carries the value on the node's input port.</param>
    /// <param name="content">The encoded content bytes. Empty when the value cannot be read.</param>
    /// <returns>Null when the value is encoded, or a failed result naming the missing or unencodable value.</returns>
    protected abstract NodeResult? TryEncodeValue(INodeContext context, out byte[] content);

    /// <summary>Reads the variable reference off the node's value field.</summary>
    /// <param name="context">The node's execution context. Carries the resolved value fields.</param>
    /// <returns>The reference, or an empty reference when the node carries none.</returns>
    private static VariableName ReadVariable(INodeContext context) =>
        context.ValueFields.TryGetValue(Name.Name, out object? resolved) && resolved is VariableName variable
            ? variable
            : new VariableName();
}

/// <summary>Writes a named string variable.</summary>
public sealed class WriteStringVariable : WriteVariableBase
{
    /// <summary>The input port carrying the value to write. The port gates the node.</summary>
    public static readonly InputPort<StringValue> Value = new("value",
        tooltip: "The text to write to the named string variable; its arrival fires the node");

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port, one output port, and one value field. Never null.</value>
    public override NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Variables",
        Description: "Writes a named string variable.",
        InputPorts: [Value.ToDescriptor()],
        OutputPorts: [Activation.ToDescriptor()],
        ValueFields: [Name.ToDescriptor()]);

    /// <summary>Encodes the string as UTF-8 text.</summary>
    /// <param name="context">The node's execution context. Carries the string on <see cref="Value"/>.</param>
    /// <param name="content">The encoded content bytes. Empty when the value cannot be read.</param>
    /// <returns>Null when the string is encoded, or a failed result when the value port carries no value.</returns>
    protected override NodeResult? TryEncodeValue(INodeContext context, out byte[] content)
    {
        InputReader inputReader = this.ReadInputs(context).Get(Value, out StringValue value);
        if (inputReader.Fail is { } fail)
        {
            content = [];
            return fail;
        }

        content = Encoding.UTF8.GetBytes(value.Text);
        return null;
    }
}

/// <summary>Writes a named integer variable.</summary>
public sealed class WriteIntVariable : WriteVariableBase
{
    /// <summary>The input port carrying the value to write. The port gates the node.</summary>
    public static readonly InputPort<IntValue> Value = new("value",
        tooltip: "The number to write to the named integer variable; its arrival fires the node");

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port, one output port, and one value field. Never null.</value>
    public override NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Variables",
        Description: "Writes a named integer variable.",
        InputPorts: [Value.ToDescriptor()],
        OutputPorts: [Activation.ToDescriptor()],
        ValueFields: [Name.ToDescriptor()]);

    /// <summary>Encodes the number as invariant UTF-8 text.</summary>
    /// <param name="context">The node's execution context. Carries the number on <see cref="Value"/>.</param>
    /// <param name="content">The encoded content bytes. Empty when the value cannot be read.</param>
    /// <returns>Null when the number is encoded, or a failed result when the value port carries no value.</returns>
    protected override NodeResult? TryEncodeValue(INodeContext context, out byte[] content)
    {
        InputReader inputReader = this.ReadInputs(context).Get(Value, out IntValue value);
        if (inputReader.Fail is { } fail)
        {
            content = [];
            return fail;
        }

        content = Encoding.UTF8.GetBytes(value.Value.ToString(CultureInfo.InvariantCulture));
        return null;
    }
}

/// <summary>Writes a named boolean variable.</summary>
public sealed class WriteBoolVariable : WriteVariableBase
{
    /// <summary>The input port carrying the value to write. The port gates the node.</summary>
    public static readonly InputPort<BoolFlag> Value = new("value",
        tooltip: "The flag to write to the named boolean variable; its arrival fires the node");

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port, one output port, and one value field. Never null.</value>
    public override NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Variables",
        Description: "Writes a named boolean variable.",
        InputPorts: [Value.ToDescriptor()],
        OutputPorts: [Activation.ToDescriptor()],
        ValueFields: [Name.ToDescriptor()]);

    /// <summary>Encodes the flag as the text true or false.</summary>
    /// <param name="context">The node's execution context. Carries the flag on <see cref="Value"/>.</param>
    /// <param name="content">The encoded content bytes. Empty when the value cannot be read.</param>
    /// <returns>Null when the flag is encoded, or a failed result when the value port carries no value.</returns>
    protected override NodeResult? TryEncodeValue(INodeContext context, out byte[] content)
    {
        InputReader inputReader = this.ReadInputs(context).Get(Value, out BoolFlag value);
        if (inputReader.Fail is { } fail)
        {
            content = [];
            return fail;
        }

        content = Encoding.UTF8.GetBytes(value.Value ? "true" : "false");
        return null;
    }
}
