using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.Variables;

/// <summary>Writes a named, typed value to the Event Stream and continues the chain.</summary>
/// <remarks>
/// The node fires when its inputs have arrived: with an activation wired, both the activation and the value
/// must arrive; with no activation wired, the value's arrival fires the node. When no value is wired, pinned,
/// or resolved from the profile, the subclass's declared default applies. The node emits the
/// value as a content-bearing <see cref="SemanticEventTypes.VariableWritten"/> event and passes one activation on
/// to the chain.
/// Variables are scoped per stream and resolve last-write-wins: the latest write of a name is the value, so a
/// second writer to one name is legal and a reader sees whichever write landed last.
/// A subclass supplies the value's type, its port, and its serialization.
/// </remarks>
public abstract class WriteVariableBase : INode
{
    /// <summary>The input port that activates the node.</summary>
    public static readonly InputPort<ActivationSignal> Activation = new("activation",
        tooltip: "The activation that makes the node write the variable");

    /// <summary>The output port that continues the chain.</summary>
    public static readonly OutputPort<ActivationSignal> ActivationOut = new("activation",
        tooltip: "The activation that continues the chain once the variable is written");

    /// <summary>The value field carrying the variable's name.</summary>
    /// <value>Defaults to an empty name, which fails the node when it reaches execution.</value>
    public static readonly ValueField<VariableName> Name = new("name", Default: new VariableName());

    /// <summary>The node's descriptor.</summary>
    /// <value>Supplied by the subclass. Never null.</value>
    public abstract NodeDescriptor Descriptor { get; }

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <remarks>The base declares none; each subclass declares the default for its value port, so an unwired, unpinned, unsurfaced value port still delivers a value.</remarks>
    /// <value>Null in the base. Each write node declares a default for its value port.</value>
    public virtual NodeDefaults? Defaults => null;

    /// <summary>Emits the value as a variable-written event and continues the chain.</summary>
    /// <remarks>
    /// The event carries the variable name and the value's content reference, and the content is stored under
    /// that reference. The node emits no other event; the engine's wrapper emits the node's start and
    /// completion events.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the activation on its activation port, the value on its value port, and the name on its value field.</param>
    /// <param name="cancellationToken">Cancels the run. Signalled when the run is stopped.</param>
    /// <returns>A completed result carrying one activation on <see cref="ActivationOut"/>, or a failed result when the variable name is empty or the value cannot be read or serialized.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled before the event is appended.</exception>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        VariableName variable = ReadVariable(context);
        if (variable.VariableId.Length == 0)
            return NodeResult.Fail("The write variable references no variable; pick one on the node's name field.");

        if (TryEncodeValue(context, out string text) is { } fail)
            return fail;

        ContentEntry entry = ContentEntry.FromText(text);

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.VariableWritten,
            new Dictionary<string, object?>
            {
                [EventDataFields.VariableId] = variable.VariableId,
                [EventDataFields.VariableName] = variable.Text,
            },
            [entry],
            cancellationToken);

        return NodeResult.SetOutputPort(ActivationOut, new ActivationSignal()).Complete();
    }

    /// <summary>Serializes the value the node received on its typed port to text.</summary>
    /// <remarks>
    /// The serialization is the subclass's own, so a reader of the same subclass decodes what its own writer produced.
    /// The base UTF-8 encodes the text and stores it as a text content entry.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the value on the node's input port.</param>
    /// <param name="text">The serialized value. Empty when the value cannot be read.</param>
    /// <returns>Null when the value is serialized, or a failed result naming the missing or unserializable value.</returns>
    protected abstract NodeResult? TryEncodeValue(INodeContext context, out string text);

    /// <summary>Reads the variable reference off the node's value field.</summary>
    /// <param name="context">The node's execution context. Carries the resolved value fields.</param>
    /// <returns>The reference, or an empty reference when the node carries none.</returns>
    private static VariableName ReadVariable(INodeContext context) =>
        context.ValueFields.TryGetValue(Name.Name, out object? resolved) && resolved is VariableName variable
            ? variable
            : new VariableName();
}
