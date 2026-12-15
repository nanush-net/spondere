using System.Text.Json;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Evaluates whether the context window has exceeded the configured truncation thresholds.</summary>
/// <remarks>
/// When <see cref="HeuristicMode"/> is off, reads the tape in reverse for the last <see cref="BaselineScanDepth"/>
/// <see cref="SemanticEventTypes.InferenceCompleted"/> events carrying <c>input_tokens</c>; the most recent one is
/// the baseline size. The estimate adds the per-item cost of the items that arrived after that event — so a window
/// that grew since the last inference (a fresh tool call and result) is counted. When the tape carries no usable
/// baseline, falls back to estimating from the context items directly. When <see cref="HeuristicMode"/>
/// is on, the tape is not read at all.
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
        tooltip: "The estimated size of the context window in tokens - the provider-reported baseline plus the estimated cost of items appended since, or the full item-based estimate in heuristic mode. Always emitted, wire it to the compaction targeting node's context_tokens port so both agree on the same number");

    /// <summary>Whether to estimate the context size from the context items instead of reading the tape.</summary>
    public static readonly ValueField<BoolFlag> HeuristicMode = new("heuristic_mode",
        new BoolFlag { Value = false });

    /// <summary>Whether token truncation is enabled. When false, <see cref="TokenLimitReached"/> is always false.</summary>
    public static readonly ValueField<BoolFlag> EnableTokenThreshold = new("enable_tokens_limit",
        new BoolFlag { Value = false });

    /// <summary>Whether image truncation is enabled. When false, <see cref="ImageLimitReached"/> is always false.</summary>
    public static readonly ValueField<BoolFlag> EnableImageThreshold = new("enable_image_limit",
        new BoolFlag { Value = false });

    /// <summary>The number of most recent <see cref="SemanticEventTypes.InferenceCompleted"/> events scanned for a usable <c>input_tokens</c>.</summary>
    private const int BaselineScanDepth = 5;

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares three input ports, three output ports, three value fields, the stream-access capability, and the thresholds-evaluated event on its surface. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Context Management",
        Description: "Checks whether the context window has grown too large. Outputs two signals - one for token size, one for image count - plus the token estimate itself. Wire the signals to the truncation node and optionally to the compaction flow, and the estimate to the compaction targeting node's context_tokens. Use an OR logic node to combine the signals when you want both truncation and compaction to fire together (single cache invalidation).",
        InputPorts: [Context.ToDescriptor(), TokenThreshold.ToDescriptor(), ImageCountThreshold.ToDescriptor()],
        OutputPorts: [TokenLimitReached.ToDescriptor(), ImageLimitReached.ToDescriptor(), ContextTokens.ToDescriptor()],
        ValueFields: [HeuristicMode.ToDescriptor(), EnableTokenThreshold.ToDescriptor(), EnableImageThreshold.ToDescriptor()],
        Capabilities: Capability.Use<IEventStreamAccess>(),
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
    /// <param name="context">The node's execution context. Carries the context window, the threshold ports, the toggles, and the stream-access capability.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying both truncation signals and the token estimate, or a failed result when an input or the capability is missing.</returns>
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

        long tokenEstimate;
        if (heuristic)
        {
            tokenEstimate = ContextEstimates.EstimateContextCost(window);
        }
        else
        {
            IEventStreamAccess? access = context.GetCapability<IEventStreamAccess>();
            if (access is null)
                return NodeResult.Fail("Stream-access capability not available.");

            BaselineEstimate? baseline = await ReadBaselineInputTokensAsync(access, cancellationToken);
            tokenEstimate = baseline is { } reading
                ? reading.Tokens + EstimateTail(window, reading.Seq)
                : ContextEstimates.EstimateContextCost(window);
        }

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

    /// <summary>Reads the most recent provider-reported context size from the tape.</summary>
    /// <remarks>
    /// Scans the last <see cref="BaselineScanDepth"/> <see cref="SemanticEventTypes.InferenceCompleted"/> events,
    /// most recent first, and returns the <c>input_tokens</c> of the most recent one carrying a number, together
    /// with that event's seq so the caller can estimate the items appended after it. Null when none carry one, so
    /// the caller falls back to the heuristic estimate. An event with no seq is treated as the end of the tape.
    /// </remarks>
    /// <param name="access">The stream access to read with.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The most recent <c>input_tokens</c> and its event seq, or null when none is present.</returns>
    private static async Task<BaselineEstimate?> ReadBaselineInputTokensAsync(IEventStreamAccess access, CancellationToken cancellationToken)
    {
        IReadOnlyList<EventEnvelope> events = await access.ReadEventsAsync(
            access.StreamId,
            new EventFilter { EventTypes = [SemanticEventTypes.InferenceCompleted] },
            0,
            cancellationToken);

        int scanned = 0;
        for (int i = events.Count - 1; i >= 0 && scanned < BaselineScanDepth; i--, scanned++)
        {
            long? tokens = ReadInputTokens(events[i]);
            if (tokens is not null)
                return new BaselineEstimate(tokens.Value, events[i].Seq ?? long.MaxValue);
        }

        return null;
    }

    /// <summary>Estimates the cost of the items that arrived after the baseline event.</summary>
    /// <remarks>
    /// Items with a seq after <paramref name="baselineSeq"/> are counted at their per-item cost. Items without a
    /// seq (injected turns) are counted too; a seq-less baseline treats everything as the tail.
    /// </remarks>
    /// <param name="window">The context window to estimate.</param>
    /// <param name="baselineSeq">The seq of the event the baseline came from.</param>
    /// <returns>The estimated token cost of the tail.</returns>
    private static long EstimateTail(LlmContext window, long baselineSeq)
    {
        long tail = 0;
        foreach (LlmContextRun run in window.Runs)
            foreach (LlmContextItem item in run.Items)
                if (item.Seq is null || item.Seq > baselineSeq)
                    tail += ContextEstimates.EstimateItemCost(item);
        return tail;
    }

    /// <summary>The most recent provider-reported context size and the seq of the event that reported it.</summary>
    /// <param name="Tokens">The <c>input_tokens</c> the provider reported.</param>
    /// <param name="Seq">The reporting event's seq, or <see cref="long.MaxValue"/> when the event carries none.</param>
    private readonly record struct BaselineEstimate(long Tokens, long Seq);

    /// <summary>Reads the <c>input_tokens</c> field off an InferenceCompleted payload.</summary>
    /// <param name="envelope">The InferenceCompleted event.</param>
    /// <returns>The token count, or null when the field is absent or not a number.</returns>
    private static long? ReadInputTokens(EventEnvelope envelope)
    {
        if (envelope.Data is not JsonElement { ValueKind: JsonValueKind.Object } data)
            return null;
        if (!data.TryGetProperty(EventDataFields.InputTokens, out JsonElement tokens))
            return null;
        return tokens.ValueKind == JsonValueKind.Number && tokens.TryGetInt64(out long value) ? value : null;
    }
}
