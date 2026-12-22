using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.Operations;

/// <summary>Composes text parts into a single string.</summary>
/// <remarks>
/// The parts arrive on one input port under And convergence, so the node starts once every connected source
/// has delivered. Parts concatenate in edge order, separated by a newline. The node holds no per-run state.
/// </remarks>
public sealed class StringComposer : INode
{
    /// <summary>The input port carrying the text parts to compose.</summary>
    public static readonly InputPort<StringValue> TextParts = new("text_parts",
        tooltip: "Text parts to compose into a single string, ordered by edge order", convergence: ConvergenceSemantics.And);

    /// <summary>The output port carrying the composed string.</summary>
    public static readonly OutputPort<StringValue> StringOut = new("string",
        tooltip: "The composed string");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no free-form inputs.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port and one output port. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Operations",
        Description: "Composes text parts into a single string.",
        InputPorts: [TextParts.ToDescriptor()],
        OutputPorts: [StringOut.ToDescriptor()]);

    /// <summary>Composes the delivered parts into a single string.</summary>
    /// <remarks>The parts concatenate in delivery order, separated by a newline.</remarks>
    /// <param name="context">The node's execution context. Carries the delivered text parts.</param>
    /// <param name="cancellationToken">Cancels the run. Signalled when the run is stopped.</param>
    /// <returns>A completed result carrying the composed string on <see cref="StringOut"/>, or a failed result when a required input is missing.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled before the node emits.</exception>
    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var reader = this.ReadInputs(context)
            .GetAll(TextParts, out IReadOnlyList<StringValue> parts);

        if (reader.Fail is { } fail)
            return Task.FromResult(fail);

        string composed = string.Join('\n', parts.Select(part => part.Text));
        return Task.FromResult(NodeResult.SetOutputPort(StringOut, new StringValue { Text = composed }).Complete());
    }
}
