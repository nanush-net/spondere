using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes;

/// <summary>Turns a trigger payload into the graph value its output ports carry.</summary>
/// <remarks>
/// The base owns the execution sequence: read the payload, parse it, record its content, then stamp the
/// parsed value on the node's output ports. A subclass supplies the parse and the recording and cannot
/// reorder them, so a parser cannot emit a value whose content went unrecorded.
/// A parser is a normal processing node to the engine: no descriptor mark distinguishes it, and it starts
/// when the payload arrives on its input port.
/// </remarks>
/// <typeparam name="T">The graph type the parse produces, which is the type the node stamps on its output ports.</typeparam>
public abstract class PayloadParserNode<T> : INode where T : class, IGraphType
{
    /// <summary>The input port carrying the trigger's payload.</summary>
    public static readonly InputPort<Payload> PayloadInput = new("payload",
        tooltip: "The trigger's raw payload, which the node parses into its output value");

    /// <summary>The node's descriptor.</summary>
    /// <value>Supplied by the subclass. Never null.</value>
    public abstract NodeDescriptor Descriptor { get; }

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Null unless the subclass declares defaults.</value>
    public abstract NodeDefaults? Defaults { get; }

    /// <summary>The reason reported when the payload is not one this parser accepts.</summary>
    /// <value>Supplied by the subclass, which names the shape it accepts. Never null.</value>
    protected abstract string ParseFailureReason { get; }

    /// <summary>Turns a payload into the value the node stamps on its output ports.</summary>
    /// <remarks>A payload the parser does not accept is an expected outcome, not an exception.</remarks>
    /// <param name="payload">The payload to parse.</param>
    /// <returns>The parsed value, or null when the payload is not one this parser accepts.</returns>
    protected abstract T? ParsePayload(Payload payload);

    /// <summary>Records the parsed payload's content at the run's entry point.</summary>
    /// <param name="context">The node's execution context, carrying the run's event emitter.</param>
    /// <param name="parsed">The value the parse produced.</param>
    /// <param name="cancellationToken">Cancels the recording.</param>
    /// <returns>A task that completes when the content is recorded.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    protected abstract Task SaveContentAsync(
        INodeContext context,
        T parsed,
        CancellationToken cancellationToken);

    /// <summary>Sets the parsed value on the node's output ports.</summary>
    /// <param name="parsed">The value the parse produced.</param>
    /// <returns>A completed result carrying the parsed value on the ports the subclass sets. Never null.</returns>
    protected abstract NodeResult StampParsed(T parsed);

    /// <summary>Parses the payload, records its content, and stamps the parsed value.</summary>
    /// <remarks>The three steps run in that order, so content is recorded only for a payload the parser accepted, and always before the value leaves the node.</remarks>
    /// <param name="context">The node's execution context. Carries the payload on the input port.</param>
    /// <param name="cancellationToken">Cancels the execution.</param>
    /// <returns>A completed result carrying the parsed value, or a failed result when the payload did not arrive or is not one this parser accepts.</returns>
    /// <exception cref="OperationCanceledException">The run is cancelled during the parse or the recording.</exception>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        var inputReader = this.ReadInputs(context)
            .Get(PayloadInput, out Payload payload);

        if (inputReader.Fail is { } fail) return fail;

        T? parsed = ParsePayload(payload);
        if (parsed is null)
            return NodeResult.Fail(ParseFailureReason);

        await SaveContentAsync(context, parsed, cancellationToken);
        return StampParsed(parsed);
    }
}
