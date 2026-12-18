using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Evaluates whether the context window has exceeded the configured truncation thresholds.</summary>
/// <remarks>
/// When <see cref="HeuristicMode"/> is off, the estimate is the context window's own <see cref="LlmContext.TokenCount"/>,
/// as measured by the context builder: anchored to the provider-reported size of the last untagged measured pass,
/// minus the cost of items removed since, plus the pending items. When <see cref="HeuristicMode"/> is on, the estimate
/// is the sum of the items' estimates instead.
/// Every evaluation emits <see cref="SemanticEventTypes.ContextThresholdsEvaluated"/> carrying the token
/// estimate, both thresholds, the image count, and both outcomes.
/// The two signal outputs are independent; the graph author wires them to the truncation targeting node and,
/// optionally, through an OR logic node to the compaction flow. Those toggles gate only the signals: the
/// <see cref="ContextTokens"/> output always carries the estimate the token check used, so the compaction flow
/// can consume it whether or not token truncation itself is enabled. The <see cref="ContextTokens"/> output
/// carries the exact estimate the token check used, for wiring to the compaction targeting node's
/// <c>input_tokens</c> input so both nodes decide from the same number.
/// </remarks>
public sealed class ContextThresholdsNode : INode
{
    /// <summary>The input port carrying the current context window.</summary>
    public static readonly InputPort<LlmContext> Context = new("context",
        tooltip: "The current context window, from the chat extractor. Used to count images and to estimate the payload size");

    /// <summary>The input port carrying the token-size threshold.</summary>
    public static readonly InputPort<IntValue> TokenThreshold = new("token_threshold",
        tooltip: "The context size, in tokens, at which token truncation applies");

    /// <summary>The input port carrying the image-count threshold.</summary>
    public static readonly InputPort<IntValue> ImageCountThreshold = new("image_count_threshold",
        tooltip: "The image count at which image truncation applies");

    /// <summary>The output port carrying the token limit signal.</summary>
    public static readonly OutputPort<BoolFlag> TokenLimitReached = new("token_limit_reached",
        tooltip: "True when the estimated context size exceeds the token threshold and token truncation is enabled");

    /// <summary>The output port carrying the image limit signal.</summary>
    public static readonly OutputPort<BoolFlag> ImageLimitReached = new("image_limit_reached",
        tooltip: "True when the image count exceeds the image threshold and image truncation is enabled");

    /// <summary>The output port carrying the token estimate the token check used this pass.</summary>
    public static readonly OutputPort<IntValue> ContextTokens = new("context_tokens",
        tooltip: "The size of the context window in tokens - the builder-measured window size, or the item-based estimate in heuristic mode. Always emitted, wire it to the compaction targeting node's context_tokens port so both agree on the same number");

    /// <summary>Whether to estimate the context size from the item estimates instead of the window's measured size.</summary>
    public static readonly ValueField<BoolFlag> HeuristicMode = new("heuristic_mode",
        new BoolFlag { Value = false });

    /// <summary>Whether token truncation is enabled. When false, <see cref="TokenLimitReached"/> is always false.</summary>
    public static readonly ValueField<BoolFlag> EnableTokenThreshold = new("enable_tokens_limit",
        new BoolFlag { Value = true });

    /// <summary>Whether image truncation is enabled. When false, <see cref="ImageLimitReached"/> is always false.</summary>
    public static readonly ValueField<BoolFlag> EnableImageThreshold = new("enable_image_limit",
        new BoolFlag { Value = true });

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares three input ports, three output ports, three value fields, and the thresholds-evaluated event on its surface. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Context Management",
        Description: "Checks whether the context window has grown too large. Outputs two signals - one for token size, one for image count - plus the token estimate itself. Wire the signals to the truncation node and optionally to the compaction flow, and the estimate to the compaction targeting node's context_tokens. Use an OR logic node to combine the signals when you want both truncation and compaction to fire together (single cache invalidation).",
        InputPorts: [Context.ToDescriptor(), TokenThreshold.ToDescriptor(), ImageCountThreshold.ToDescriptor()],
        OutputPorts: [TokenLimitReached.ToDescriptor(), ImageLimitReached.ToDescriptor(), ContextTokens.ToDescriptor()],
        ValueFields: [HeuristicMode.ToDescriptor(), EnableTokenThreshold.ToDescriptor(), EnableImageThreshold.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.ContextThresholdsEvaluated)]);

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The toggles and the heuristic mode are value fields.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>Evaluates the thresholds and emits the two truncation signals and the token estimate.</summary>
    /// <remarks>
    /// The token estimate is always computed and emitted on <see cref="ContextTokens"/>, whether or not the
    /// toggles are enabled — the compaction flow consumes it regardless of the truncation toggles. The toggles
    /// gate only the bool signals: when a toggle is off, its signal is false.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the context window, the threshold ports, and the toggles.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying both truncation signals and the token estimate. Fails when an input cannot be read.</returns>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        bool heuristic = ((BoolFlag)context.ValueFields[HeuristicMode.Name]).Value;
        bool tokenTruncate = ((BoolFlag)context.ValueFields[EnableTokenThreshold.Name]).Value;
        bool imageTruncate = ((BoolFlag)context.ValueFields[EnableImageThreshold.Name]).Value;

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(Context, out LlmContext window)
            .GetFirst(TokenThreshold, out IntValue tokenThreshold)
            .GetFirst(ImageCountThreshold, out IntValue imageCountThreshold);

        if (inputReader.Fail is { } fail)
            return fail;

        long tokenEstimate = heuristic
            ? ContextEstimates.EstimateContextCost(window)
            : window.TokenCount;

        int imageCount = ContextEstimates.CountImages(window);
        bool tokenLimitReached = tokenTruncate && tokenEstimate > tokenThreshold.Value;
        bool imageLimitReached = imageTruncate && imageCount > imageCountThreshold.Value;

        await context.EventEmitter.EmitAsync(
            SemanticEventTypes.ContextThresholdsEvaluated,
            new Dictionary<string, object?>
            {
                [EventDataFields.EstimatedTokens] = tokenEstimate,
                [EventDataFields.TokenThreshold] = tokenThreshold.Value,
                [EventDataFields.TokenLimitReached] = tokenLimitReached,
                [EventDataFields.ImageCount] = imageCount,
                [EventDataFields.ImageCountThreshold] = imageCountThreshold.Value,
                [EventDataFields.ImageLimitReached] = imageLimitReached,
            },
            contentEntries: null,
            cancellationToken);

        return NodeResult.SetOutputPort(TokenLimitReached, new BoolFlag { Value = tokenLimitReached })
            .Set(ImageLimitReached, new BoolFlag { Value = imageLimitReached })
            .Set(ContextTokens, new IntValue { Value = (int)Math.Min(tokenEstimate, int.MaxValue) })
            .Complete();
    }

}
