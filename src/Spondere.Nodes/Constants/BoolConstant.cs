using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.Constants;

/// <summary>Emits a fixed boolean flag on activation.</summary>
/// <remarks>
/// The constant lives in the node's value field, so a profile supplies it. A constant true feeds a loop
/// exit's condition for a counted loop; a constant of either value forces a branch one way.
/// Every emission emits <see cref="SemanticEventTypes.BoolConstantEmitted"/> carrying the flag that was emitted.
/// The node holds no per-run state.
/// </remarks>
public sealed class BoolConstant : INode
{
    /// <summary>The input port that activates the node.</summary>
    public static readonly InputPort<ActivationSignal> Activation = new("activation",
        tooltip: "The activation that makes the node emit its constant");

    /// <summary>The value field carrying the constant.</summary>
    /// <value>Defaults to true. A profile value overrides the default.</value>
    public static readonly ValueField<BoolFlag> Value = new("value", Default: new BoolFlag { Value = true });

    /// <summary>The output port carrying the constant.</summary>
    public static readonly OutputPort<BoolFlag> BoolOut = new("bool",
        tooltip: "The fixed boolean flag the node's value field holds");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The constant lives in the node's value field.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port, one output port, one value field, and the emitted event. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Constants",
        Description: "Emits a fixed boolean flag on activation.",
        InputPorts: [Activation.ToDescriptor()],
        OutputPorts: [BoolOut.ToDescriptor()],
        ValueFields: [Value.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.BoolConstantEmitted)]);

    /// <summary>Emits the configured constant on the output port.</summary>
    /// <remarks>
    /// The node performs no processing. The value field always resolves through the config chain, so the read
    /// never misses. Every emission also emits <see cref="SemanticEventTypes.BoolConstantEmitted"/> carrying the flag.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the value field's resolved value.</param>
    /// <param name="cancellationToken">Cancels the run. Signalled when the run is stopped.</param>
    /// <returns>A completed result carrying the constant on <see cref="BoolOut"/>. Never fails.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled before the event is appended or the flag is emitted.</exception>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        BoolFlag flag = (BoolFlag)context.ValueFields[Value.Name];

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.BoolConstantEmitted,
            new Dictionary<string, object?>
            {
                [EventDataFields.Value] = flag.Value,
            },
            contentEntries: null,
            cancellationToken);

        return NodeResult.SetOutputPort(BoolOut, flag).Complete();
    }
}
