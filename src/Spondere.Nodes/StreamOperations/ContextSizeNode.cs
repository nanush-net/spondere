using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Outputs the token size of the context window.</summary>
/// <remarks>The node reads the window's token count and emits it. The node emits no events.</remarks>
public sealed class ContextSizeNode : INode
{
    /// <summary>The input port carrying the context window.</summary>
    public static readonly InputPort<LlmContext> Context = new("context",
        tooltip: "The input context window to get the measurement from");

    /// <summary>The output port carrying the window's token count.</summary>
    public static readonly OutputPort<IntValue> Tokens = new("tokens",
        tooltip: "The context window size in tokens");

    /// <summary>The node's default values for free-form inputs.</summary>
    /// <value>Always null. The window arrives on the input port.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>The descriptor declares one input port and one output port. It is never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Context Management",
        Description: "Emits the context window's token count on the tokens port.",
        InputPorts: [Context.ToDescriptor()],
        OutputPorts: [Tokens.ToDescriptor()]);

    /// <summary>Reads the window and emits its token count.</summary>
    /// <param name="context">The execution context carries the context window.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the token count. The node fails when the input cannot be read.</returns>
    public Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(Context, out LlmContext window);

        if (inputReader.Fail is { } fail)
            return Task.FromResult(fail);

        return Task.FromResult(
            NodeResult.SetOutputPort(Tokens, new IntValue { Value = window.TokenCount }).Complete());
    }
}
