using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.Logic;

/// <summary>Emits whether the current value passed a multiple of the interval that the last value has not passed.</summary>
/// <remarks>
/// The gate divides the current value and the last value by the interval.
/// The division uses integers. The remainder is discarded.
/// The gate fires when the quotient of the current value is larger than the quotient of the last value.
/// One pass fires the gate at most one time.
/// An equal or lower quotient does not fire the gate.
/// A value that falls below a multiple and rises above it again fires the gate again.
/// The gate holds no state between passes.
/// The comparison works across passes only when a variable feeds the last input.
/// That variable must be written on every pass.
/// The gate uses the absolute value of each input before dividing.
/// A non-positive interval makes the node fail.
/// </remarks>
public sealed class IntervalGateNode : INode
{
    /// <summary>The input port carrying the current value.</summary>
    public static readonly InputPort<IntValue> Current = new("current",
        tooltip: "The value the gate checks. Usually the token count of the context window.");

    /// <summary>The input port carrying the value to compare against.</summary>
    public static readonly InputPort<IntValue> Last = new("last",
        tooltip: "The previous value. Wire it from a variable that is written on every pass.");

    /// <summary>The input port carrying the interval.</summary>
    public static readonly InputPort<IntValue> Interval = new("interval",
        tooltip: "The interval between compared steps. The gate fires when the current value passes a multiple of this value. The value must be positive.");

    /// <summary>The output port carrying the current value, unchanged.</summary>
    public static readonly OutputPort<IntValue> CurrentOut = new("current_out",
        tooltip: "The node passes the current value through. Wire it to a variable write so the next pass can compare against it.");

    /// <summary>The output port carrying whether the gate fired.</summary>
    public static readonly OutputPort<BoolFlag> IntervalCrossed = new("interval_crossed",
        tooltip: "The output is true when the current value passed a multiple of the interval, false otherwise.");

    /// <summary>The output port carrying the activation delivered when the gate fires.</summary>
    public static readonly OutputPort<ActivationSignal> ActivationOut = new("activation",
        tooltip: "The node emits this activation only when the gate fires.");

    /// <summary>The node's default values for free-form inputs.</summary>
    /// <value>Always null. The three inputs arrive on ports.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares three input ports and three output ports. Never null. Emits no events.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Logic",
        Description: "Emits true and an activation when the current value passes a multiple of the interval that the last value has not passed.",
        InputPorts: [Current.ToDescriptor(), Last.ToDescriptor(), Interval.ToDescriptor()],
        OutputPorts: [ActivationOut.ToDescriptor(), IntervalCrossed.ToDescriptor(), CurrentOut.ToDescriptor()]);

    /// <summary>Compares the two values against the interval and emits the outcome.</summary>
    /// <param name="context">The node's execution context. Carries the current value, the last value, and the interval.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the outcome, the unchanged current value, and, when the gate fires, the activation. The node fails when an input cannot be read or the interval is not positive.</returns>
    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(Current, out IntValue current)
            .GetFirst(Last, out IntValue last)
            .GetFirst(Interval, out IntValue interval);

        if (inputReader.Fail is { } fail)
            return Task.FromResult(fail);

        if (interval.Value <= 0)
            return Task.FromResult(NodeResult.Fail($"Interval must be positive; got {interval.Value}."));

        long currentAbs = Math.Abs((long)current.Value);
        long lastAbs = Math.Abs((long)last.Value);
        bool crossed = currentAbs / interval.Value > lastAbs / interval.Value;

        OutputBuilder outputs = NodeResult.SetOutputPort(IntervalCrossed, new BoolFlag { Value = crossed })
            .Set(CurrentOut, new IntValue { Value = current.Value });
        if (crossed)
            outputs.Set(ActivationOut, new ActivationSignal());

        return Task.FromResult(outputs.Complete());
    }
}
