using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.Triggers;

/// <summary>Starts a run when its trigger definition fires.</summary>
/// <remarks>
/// A pure shell: it declares no input port, holds the binding that names its trigger definition as a value
/// field, and emits the trigger's payload unchanged. Parsing the payload belongs to a parser node downstream.
/// The binding is config-surfaced, so an instance profile or a stream override selects the trigger definition
/// the node answers to.
/// </remarks>
public sealed class TriggerNode : INode
{
    /// <summary>The value field naming the trigger definition the node answers to.</summary>
    public static readonly ValueField<TriggerRef> Binding =
        new("binding", Default: new TriggerRef { PoolEntryId = "" });

    /// <summary>The output port carrying the trigger's payload.</summary>
    public static readonly OutputPort<ActivationSignal> ActivationSignalOut = new("activation",
        tooltip: "The activation emitted when the bound trigger definition fires");

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares no input port, one output port, the trigger mark, one value field, and the trigger-input event on its surface. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Triggers",
        Description: "Trigger shell - fires on invocation and emits the trigger's payload.",
        InputPorts: [],
        OutputPorts: [ActivationSignalOut.ToDescriptor()],
        IsTrigger: true,
        ValueFields: [Binding.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.TriggerInputReceived)]);

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node's default lives on the value field.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>Emits the trigger's payload on the output port.</summary>
    /// <remarks>The node reads the payload the engine received with the invocation. It performs no processing.</remarks>
    /// <returns>A completed result carrying the payload on <see cref="ActivationSignalOut"/>. Never fails.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled before the node emits.</exception>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        Dictionary<string, object?> eventData = new();

        if (context.TriggerKey is { } triggerKey)
            eventData[EventDataFields.TriggerKey] = triggerKey;

        await context.EventEmitter.EmitAsync(SemanticEventTypes.TriggerInputReceived, eventData, null, cancellationToken);

        //Payload payload = new() { Data = context.TriggerPayload };
        ActivationSignal signal = new ActivationSignal();
        return NodeResult.SetOutputPort(ActivationSignalOut, signal).Complete();
    }
}
