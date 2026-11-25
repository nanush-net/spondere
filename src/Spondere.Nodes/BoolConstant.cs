using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes;

/// <summary>Emits a fixed boolean flag on activation.</summary>
/// <remarks>
/// The constant lives in the node's value field, so a profile supplies it. A constant true feeds a loop
/// exit's condition for a counted loop; a constant of either value forces a branch one way. The node emits
/// no semantic event of its own; the engine's wrapper emits the node's start and completion events. The
/// node holds no per-run state.
/// </remarks>
public sealed class BoolConstant : INode
{
    /// <summary>The input port that activates the node.</summary>
    public static readonly InputPort<ActivationSignal> Activation = new("activation", required: false,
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
    /// <value>Declares one input port, one output port, and one value field. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Spondere",
        Description: "Emits a fixed boolean flag on activation.",
        InputPorts: [Activation.ToDescriptor()],
        OutputPorts: [BoolOut.ToDescriptor()],
        ValueFields: [Value.ToDescriptor()]);

    /// <summary>Emits the configured constant on the output port.</summary>
    /// <remarks>The node performs no processing. The value field always resolves through the config chain, so the read never misses.</remarks>
    /// <param name="context">The node's execution context. Carries the value field's resolved value.</param>
    /// <param name="cancellationToken">Cancels the run. Signalled when the run is stopped.</param>
    /// <returns>A completed result carrying the constant on <see cref="BoolOut"/>. Never fails.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled before the node emits.</exception>
    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        BoolFlag flag = (BoolFlag)context.ValueFields[Value.Name];
        return Task.FromResult(NodeResult.SetOutputPort(BoolOut, flag).Complete());
    }
}
