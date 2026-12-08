using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.Triggers;

/// <summary>Starts its downstream when the run is about to abort.</summary>
/// <remarks>
/// A pure shell: it is fired by the engine's pre-terminal phase, not by a trigger definition, so it holds no
/// binding and declares no input port. There is no payload; the node emits its trigger event and an activation
/// for its downstream. The engine names the pre-terminal trigger nodes by type, so this node is auto-bound to
/// the abort phase with no configuration.
/// </remarks>
public sealed class PreRunAbortedTriggerNode : INode
{
    /// <summary>The output port carrying the activation the pre-terminal phase produces.</summary>
    public static readonly OutputPort<ActivationSignal> ActivationSignalOut = new("activation",
        tooltip: "The activation emitted when the an `about run` has been requested or a run has failed, use this to perform any state cleanup and variable resets");

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares no input port, one output port, the trigger mark, no value fields, and the pre-run-abort event on its surface. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Triggers",
        Description: "Fires when the run is about to abort.",
        InputPorts: [],
        OutputPorts: [ActivationSignalOut.ToDescriptor()],
        IsTrigger: true,
        ValueFields: [],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.PreRunAbortTriggered)]);

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node has no value fields.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>Emits the pre-run-abort event and the activation.</summary>
    /// <param name="context">The node's execution context.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the activation on <see cref="ActivationSignalOut"/>. Never fails.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled before the node emits.</exception>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        Dictionary<string, object?> eventData = new();

        if (context.TriggerKey is { } triggerKey)
            eventData[EventDataFields.TriggerKey] = triggerKey;

        await context.EventEmitter.EmitAsync(SemanticEventTypes.PreRunAbortTriggered, eventData, null, cancellationToken);

        return NodeResult.SetOutputPort(ActivationSignalOut, new ActivationSignal()).Complete();
    }
}
