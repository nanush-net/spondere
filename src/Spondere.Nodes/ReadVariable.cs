using System.Globalization;
using System.Text;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes;

/// <summary>Reads a named, typed variable from the Event Stream.</summary>
/// <remarks>
/// On activation the node reads the latest <see cref="SemanticEventTypes.VariableWritten"/> event for its name,
/// resolves the write's content, and emits it on the typed value port. The read is recorded as a minimal
/// <see cref="SemanticEventTypes.VariableRead"/> event carrying the write's sequence number and the content
/// reference that was read.
/// The read filter narrows by event type only, so the name discriminates inside the scan: a second write to the
/// same name is picked up by the next activation, which is how a mid-run update reaches an in-loop reader.
/// A read with no prior write fails the node with a named outcome - expected failures are data.
/// </remarks>
public abstract class ReadVariableBase : EventStreamReaderNode
{
    /// <summary>The input port that activates the node.</summary>
    public static readonly InputPort<ActivationSignal> Activation = new("activation",
        tooltip: "The activation that starts the read of the named variable");

    /// <summary>The value field carrying the variable's name.</summary>
    /// <value>Defaults to an empty name, which fails the node when it reaches execution.</value>
    public static readonly ValueField<VariableName> Name = new("name", Default: new VariableName());

    /// <summary>The event filter the read scans.</summary>
    /// <value>Variable writes, matched by event type name only.</value>
    private static readonly EventFilter VariableWrittenFilter =
        new() { EventTypes = [SemanticEventTypes.VariableWritten] };

    /// <summary>The node's descriptor.</summary>
    /// <value>Supplied by the subclass. Never null.</value>
    public abstract override NodeDescriptor Descriptor { get; }

    /// <summary>Selects the variable writes to read.</summary>
    /// <remarks>The reference is checked here so a node with no variable fails before the stream is read at all.</remarks>
    /// <param name="context">The node's execution context. Carries the variable reference on the value field.</param>
    /// <param name="filter">The populated filter.</param>
    /// <returns>Null when the filter is populated, or a failed result when the node references no variable.</returns>
    protected override NodeResult? TryBuildReadFilter(INodeContext context, out EventFilter filter)
    {
        filter = VariableWrittenFilter;

        return ReadVariable(context).VariableId.Length > 0
            ? null
            : NodeResult.Fail("The read variable references no variable; pick one on the node's name field.");
    }

    /// <summary>Reads the latest write of the named variable and emits it on the value port.</summary>
    /// <remarks>
    /// The scan takes the last matching write, so the read resolves last-write-wins. A write whose content does
    /// not resolve is a defect: content is content-addressed and append-only, so a dangling reference means the
    /// store lost content. The node fails rather than returning a value it could not read.
    /// A value that does not decode as the port's type fails the node without a read event, so the stream records
    /// no read of a value the node never produced.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the variable name on the value field.</param>
    /// <param name="events">The variable writes, in append order.</param>
    /// <param name="access">The stream access the node read with, for resolving content.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A completed result carrying the value on the typed output port, or a failed result naming the missing write, the unresolvable content, or the value that did not decode.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled during the content read.</exception>
    protected override async Task<NodeResult> BuildResultAsync(
        INodeContext context,
        IReadOnlyList<EventEnvelope> events,
        IEventStreamAccess access,
        CancellationToken cancellationToken)
    {
        VariableName variable = ReadVariable(context);

        EventEnvelope? lastWrite = LastWriteFor(events, variable.VariableId);
        if (lastWrite is null)
            return NodeResult.Fail(
                $"Variable '{variable.Text}' has not been written yet; write it before reading it.");

        if (!TryGetContentRef(lastWrite, out string contentRef))
            return NodeResult.Fail(
                $"Variable '{variable.Text}' was written without a content_ref; the write carries no value.");

        ReadOnlyMemory<byte>? content = await access.GetContentAsync(contentRef, cancellationToken);
        if (content is null)
            return NodeResult.Fail(
                $"Content '{contentRef}' not found; the write of variable '{variable.Text}' references a dangling content_ref.");

        NodeResult completed = BuildCompleted(variable.Text, content.Value);
        if (completed.Status != NodeStatus.Completed)
            return completed;

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.VariableRead,
            new Dictionary<string, object?>
            {
                [EventDataFields.VariableId] = variable.VariableId,
                [EventDataFields.VariableName] = variable.Text,
                [EventDataFields.VariableSeq] = lastWrite.Seq,
                [EventDataFields.ContentRef] = contentRef,
            },
            null,
            null,
            cancellationToken);

        return completed;
    }

    /// <summary>Decodes the content that was read and completes the node with it on the typed output port.</summary>
    /// <remarks>The encoding is the subclass's own, so the bytes a reader decodes are the bytes its own writer produced.</remarks>
    /// <param name="variableName">The variable the content was read from, for the failure's problem statement.</param>
    /// <param name="content">The resolved content bytes.</param>
    /// <returns>A completed result carrying the value, or a failed result naming the variable and the type it could not decode as.</returns>
    protected abstract NodeResult BuildCompleted(string variableName, ReadOnlyMemory<byte> content);

    /// <summary>Finds the latest write of one variable.</summary>
    /// <remarks>The id is the key, so a rename of the variable leaves the match intact.</remarks>
    /// <param name="events">The variable writes, in append order.</param>
    /// <param name="variableId">The variable declaration to find.</param>
    /// <returns>The last write of the variable, or null when the stream holds none.</returns>
    private static EventEnvelope? LastWriteFor(IReadOnlyList<EventEnvelope> events, string variableId)
    {
        EventEnvelope? lastWrite = null;

        foreach (EventEnvelope envelope in events)
        {
            if (ReadEnvelopeDataField(envelope, EventDataFields.VariableId) == variableId)
                lastWrite = envelope;
        }

        return lastWrite;
    }

    /// <summary>Reads the variable reference off the node's value field.</summary>
    /// <param name="context">The node's execution context. Carries the resolved value fields.</param>
    /// <returns>The reference, or an empty reference when the node carries none.</returns>
    private static VariableName ReadVariable(INodeContext context) =>
        context.ValueFields.TryGetValue(Name.Name, out object? resolved) && resolved is VariableName variable
            ? variable
            : new VariableName();
}

/// <summary>Reads a named string variable.</summary>
public sealed class ReadStringVariable : ReadVariableBase
{
    /// <summary>The output port carrying the read value.</summary>
    public static readonly OutputPort<StringValue> Value = new("value",
        tooltip: "The text of the named string variable's latest write");

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port, one output port, one value field, and the stream-access capability. Never null.</value>
    public override NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Variables",
        Description: "Reads a named string variable.",
        InputPorts: [Activation.ToDescriptor()],
        OutputPorts: [Value.ToDescriptor()],
        Capabilities: Capability.Use<IEventStreamAccess>(),
        ValueFields: [Name.ToDescriptor()]);

    /// <summary>Decodes the content as UTF-8 text.</summary>
    /// <param name="variableName">The variable the content was read from.</param>
    /// <param name="content">The resolved content bytes.</param>
    /// <returns>A completed result carrying the string on <see cref="Value"/>. Never fails.</returns>
    protected override NodeResult BuildCompleted(string variableName, ReadOnlyMemory<byte> content) =>
        NodeResult.SetOutputPort(Value, new StringValue { Text = Encoding.UTF8.GetString(content.Span) }).Complete();
}

/// <summary>Reads a named integer variable.</summary>
public sealed class ReadIntVariable : ReadVariableBase
{
    /// <summary>The output port carrying the read value.</summary>
    public static readonly OutputPort<IntValue> Value = new("value",
        tooltip: "The number from the named integer variable's latest write");

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port, one output port, one value field, and the stream-access capability. Never null.</value>
    public override NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Variables",
        Description: "Reads a named integer variable.",
        InputPorts: [Activation.ToDescriptor()],
        OutputPorts: [Value.ToDescriptor()],
        Capabilities: Capability.Use<IEventStreamAccess>(),
        ValueFields: [Name.ToDescriptor()]);

    /// <summary>Decodes the content as an invariant integer.</summary>
    /// <param name="variableName">The variable the content was read from.</param>
    /// <param name="content">The resolved content bytes.</param>
    /// <returns>A completed result carrying the number on <see cref="Value"/>, or a failed result when the content is not an integer.</returns>
    protected override NodeResult BuildCompleted(string variableName, ReadOnlyMemory<byte> content)
    {
        string text = Encoding.UTF8.GetString(content.Span);

        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
            ? NodeResult.SetOutputPort(Value, new IntValue { Value = value }).Complete()
            : NodeResult.Fail($"Variable '{variableName}' holds '{text}', which is not an integer.");
    }
}

/// <summary>Reads a named boolean variable.</summary>
public sealed class ReadBoolVariable : ReadVariableBase
{
    /// <summary>The output port carrying the read value.</summary>
    public static readonly OutputPort<BoolFlag> Value = new("value",
        tooltip: "The flag from the named boolean variable's latest write");

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port, one output port, one value field, and the stream-access capability. Never null.</value>
    public override NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Variables",
        Description: "Reads a named boolean variable.",
        InputPorts: [Activation.ToDescriptor()],
        OutputPorts: [Value.ToDescriptor()],
        Capabilities: Capability.Use<IEventStreamAccess>(),
        ValueFields: [Name.ToDescriptor()]);

    /// <summary>Decodes the content as the text true or false.</summary>
    /// <param name="variableName">The variable the content was read from.</param>
    /// <param name="content">The resolved content bytes.</param>
    /// <returns>A completed result carrying the flag on <see cref="Value"/>, or a failed result when the content is not a flag.</returns>
    protected override NodeResult BuildCompleted(string variableName, ReadOnlyMemory<byte> content)
    {
        string text = Encoding.UTF8.GetString(content.Span);

        return bool.TryParse(text, out bool value)
            ? NodeResult.SetOutputPort(Value, new BoolFlag { Value = value }).Complete()
            : NodeResult.Fail($"Variable '{variableName}' holds '{text}', which is not a boolean.");
    }
}
