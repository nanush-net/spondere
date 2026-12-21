using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;
using Spondere.Nodes.ContextWindow.Helpers;

namespace Spondere.Nodes.ContextWindow;

/// <summary>Checks whether the context window has exceeded the configured thresholds and reports the outcomes.</summary>
/// <remarks>
/// A tap, not a transform: the node passes nothing on and carries no size of its own — the sizes come from the
/// window itself (<see cref="LlmContext.TokenCount"/> and the image count). It exists for hysteresis (trigger
/// high, reduce deep) and for fan-out (one crossing activating a set of strategy nodes); the strategy nodes
/// enforce their targets continuously and do not need it.
/// Both outputs deliver on every fire; the values say whether each threshold is crossed. Wire a bool output
/// into a gate or an OR node to route on a crossing.
/// <see cref="SemanticEventTypes.ContextThresholdsEvaluated"/> is emitted on every fire with the measured value,
/// the threshold, and the outcome for both features.
/// </remarks>
public sealed class ContextThresholdsNode : INode
{
    /// <summary>The input port carrying the current context window.</summary>
    public static readonly InputPort<LlmContext> Context = new("context",
        tooltip: "The current context window, from the context builder. Sizes are read from the window");

    /// <summary>The input port carrying the token-size threshold.</summary>
    public static readonly InputPort<IntValue> TokenThreshold = new("token_threshold",
        tooltip: "The context size, in tokens, above which the token output is true");

    /// <summary>The input port carrying the image-count threshold.</summary>
    public static readonly InputPort<IntValue> ImageCountThreshold = new("image_count_threshold",
        tooltip: "The image count above which the image output is true");

    /// <summary>The output port reporting whether the token threshold is crossed.</summary>
    public static readonly OutputPort<BoolFlag> TokensLimitReached = new("tokens_limit_reached",
        tooltip: "True on every fire in which the window's token count exceeds the threshold, false otherwise");

    /// <summary>The output port reporting whether the image threshold is crossed.</summary>
    public static readonly OutputPort<BoolFlag> ImagesLimitReached = new("images_limit_reached",
        tooltip: "True on every fire in which the window's image count exceeds the threshold, false otherwise");

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The thresholds arrive as inputs.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares three input ports, two output ports, and the threshold-evaluation event on its surface. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Context Window",
        Description: "Checks whether the context window has grown past the configured thresholds. Delivers true on the matching output for each threshold crossed, false otherwise. Wire an output to gate a strategy node.",
        InputPorts: [Context.ToDescriptor(), TokenThreshold.ToDescriptor(), ImageCountThreshold.ToDescriptor()],
        OutputPorts: [TokensLimitReached.ToDescriptor(), ImagesLimitReached.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.ContextThresholdsEvaluated)]);

    /// <summary>Reads the window's sizes and reports whether each threshold is crossed.</summary>
    /// <remarks>Emits <see cref="SemanticEventTypes.ContextThresholdsEvaluated"/> on every fire, carrying the measured value, the threshold, and the outcome for both features.</remarks>
    /// <param name="context">The node's execution context. Carries the context window and the thresholds.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying both threshold outcomes. Fails when an input cannot be read.</returns>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(Context, out LlmContext window)
            .GetFirst(TokenThreshold, out IntValue tokenThreshold)
            .GetFirst(ImageCountThreshold, out IntValue imageCountThreshold);

        if (inputReader.Fail is { } fail)
            return fail;

        int imageCount = ContextEstimates.CountImages(window);
        bool tokensReached = window.TokenCount > tokenThreshold.Value;
        bool imagesReached = imageCount > imageCountThreshold.Value;

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.ContextThresholdsEvaluated,
            new Dictionary<string, object?>
            {
                [EventDataFields.EstimatedTokens] = window.TokenCount,
                [EventDataFields.TokenThreshold] = tokenThreshold.Value,
                [EventDataFields.TokenLimitReached] = tokensReached,
                [EventDataFields.ImageCount] = imageCount,
                [EventDataFields.ImageCountThreshold] = imageCountThreshold.Value,
                [EventDataFields.ImageLimitReached] = imagesReached
            },
            null,
            cancellationToken);

        return NodeResult.SetOutputPort(TokensLimitReached, new BoolFlag { Value = tokensReached })
            .Set(ImagesLimitReached, new BoolFlag { Value = imagesReached })
            .Complete();
    }
}
