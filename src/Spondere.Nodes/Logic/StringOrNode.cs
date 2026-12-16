using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.Logic;

/// <summary>Feeds the string sources into one consumer. The node fires on every arrival.</summary>
/// <remarks>
/// Each delivery from a wired source starts the node once, and the delivered string is passed on unchanged.
/// When several sources deliver before the node starts, the first delivery wins. No delivery order is defined
/// between sources. Which one delivers first is a property of the run.
/// If more than one wired branch can fire, the consumer runs once per delivery. Wire mutually exclusive
/// branches to route a single outcome onward. The node performs no selection of its own.
/// </remarks>
public sealed class StringOrNode : INode
{
    /// <summary>The input port carrying the string sources. Each delivery starts the node.</summary>
    public static readonly InputPort<StringValue> StringIn = new("string",
        convergence: ConvergenceSemantics.Or,
        tooltip: "Fires each time a source delivers. If several wired branches deliver, the node fires once per delivery.");

    /// <summary>The output port carrying the string that arrived.</summary>
    public static readonly OutputPort<StringValue> StringOut = new("string",
        tooltip: "The delivered string, passed through unchanged");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The node takes no value fields.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares one input port and one output port. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Logic",
        Description: "Fires on every arrival and passes the delivered string on. If several wired branches can deliver, the node runs once per delivery.",
        InputPorts: [StringIn.ToDescriptor()],
        OutputPorts: [StringOut.ToDescriptor()]);

    /// <summary>Emits the delivered string unchanged.</summary>
    /// <param name="context">The node's execution context. Carries the arriving string.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the delivered string, or a failed result when no input can be read.</returns>
    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(StringIn, out StringValue value);

        if (inputReader.Fail is { } fail)
            return Task.FromResult(fail);

        return Task.FromResult(NodeResult.SetOutputPort(StringOut, value).Complete());
    }
}
