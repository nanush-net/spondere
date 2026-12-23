using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.Logic;

/// <summary>Emits the inverse of the input flag.</summary>
/// <remarks>
/// The node holds no per-run state.
/// Every evaluation emits <see cref="SemanticEventTypes.ConditionEvaluated"/> with the statement as evaluated and the outcome.
/// </remarks>
public sealed class BoolInvertNode : INode
{
    /// <summary>The input port carrying the flag to invert.</summary>
    public static readonly InputPort<BoolFlag> BoolIn = new("bool",
        tooltip: "The flag to invert");

    /// <summary>The output port carrying the inverted flag.</summary>
    public static readonly OutputPort<BoolFlag> BoolOut = new("bool",
        tooltip: "Pass true when the input is false, false when the input is true");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no value fields.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port, one output port, and the emitted event. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Logic",
        Description: "Boolean invert - emits the inverse of the input flag." +
                     "\nExample: bool = true, then the bool output passes false.",
        InputPorts: [BoolIn.ToDescriptor()],
        OutputPorts: [BoolOut.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.ConditionEvaluated)]);

    /// <summary>Reads the input flag and emits its inverse.</summary>
    /// <remarks>
    /// One <see cref="SemanticEventTypes.ConditionEvaluated"/> is emitted per evaluation.
    /// The statement marks the negation inline.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the input flag.</param>
    /// <param name="cancellationToken">Cancels the run. Signalled before the event is appended.</param>
    /// <returns>A completed result carrying the inverted flag on <see cref="BoolOut"/>. Fails when the input carries no value.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled before the event is appended.</exception>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(BoolIn, out BoolFlag value);

        if (inputReader.Fail is { } fail)
            return fail;

        bool result = !value.Value;

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.ConditionEvaluated,
            new Dictionary<string, object?>
            {
                [EventDataFields.Statement] = $"!{(value.Value ? "true" : "false")}",
                [EventDataFields.Outcome] = result ? "true" : "false",
            },
            contentEntries: null,
            cancellationToken);

        return NodeResult.SetOutputPort(BoolOut, new BoolFlag { Value = result }).Complete();
    }
}
