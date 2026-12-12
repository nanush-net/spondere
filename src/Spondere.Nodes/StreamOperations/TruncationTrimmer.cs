using System.Text.Json;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Applies a <see cref="TruncationConfig"/> to the runs the forward walk built.</summary>
/// <remarks>
/// Truncation is a view-time filter: it removes items from the context window and writes nothing to the
/// stream. The drop unit is the item, not the run — a run (one graph evaluation, possibly many iterations)
/// is never dropped wholesale; individual items inside it are.
/// Token truncation drops items from the front of the window until the estimated total is at most the
/// configured target. Drops are oldest-first and prefix-shaped, except that a drop never separates a tool
/// call from its result: when the cut falls between them, the cut snaps forward to take the partner too.
/// Image truncation runs on the surviving items and drops the oldest images first: an image message part is
/// dropped on its own (the message survives as text), and a tool result carrying an image drops together
/// with its tool call.
/// Both trims respect the same floor: at least <see cref="MinimumRecentItems"/> items always survive, tool
/// call and result counting as items. The floor is global across the whole window — never per run. Runs left with no items are dropped from the window; a surviving run's
/// <see cref="LlmContextRun.StartSeq"/> is recomputed from its first surviving item.
/// </remarks>
internal static class TruncationTrimmer
{
    /// <summary>The number of most recent items every trim preserves, counting messages, tool calls, and tool results.</summary>
    private const int MinimumRecentItems = 4;

    /// <summary>The byte count of one megabyte, the unit of <see cref="TruncationConfig.ImageMbThreshold"/>.</summary>
    private const decimal BytesPerMegabyte = 1_048_576m;

    /// <summary>Applies the configured truncations to the runs, in order: token trim, then image trim.</summary>
    /// <remarks>
    /// Does nothing when both toggles are off, so an unconfigured extractor produces the untrimmed window.
    /// Each toggle gates its own mechanism; coupling decides which trigger fires them. In coupled mode
    /// (<see cref="TruncationConfig.TruncateTogether"/>) a trigger on either side fires every enabled
    /// trim; in independent mode each enabled trim fires only on its own triggers. Both triggers are
    /// evaluated on the window as it enters the trim, and the image trim runs on what the token trim leaves.
    /// </remarks>
    /// <param name="runs">The runs the forward walk produced, in order.</param>
    /// <param name="inferenceCompleted">The InferenceCompleted events read alongside the content-bearing events, in stream order. Used for per-item token estimation.</param>
    /// <param name="config">The truncation settings.</param>
    /// <returns>The surviving runs, in order.</returns>
    public static IReadOnlyList<LlmContextRun> Apply(
        IReadOnlyList<LlmContextRun> runs,
        IReadOnlyList<EventEnvelope> inferenceCompleted,
        TruncationConfig config)
    {
        if (!config.EnableTokenTruncation && !config.EnableImageTruncation)
            return runs;

        IReadOnlyDictionary<int, long>? costs = config.EnableTokenTruncation
            ? EstimateItemCosts(runs, inferenceCompleted)
            : null;

        bool tokenTrigger = costs is not null && TotalCost(runs, costs) > config.TokenThreshold;
        bool imageTrigger = config.EnableImageTruncation && ImageTrigger(MeasureImages(runs), config);

        bool anyTrigger = tokenTrigger || imageTrigger;
        bool runToken = config.EnableTokenTruncation && (config.TruncateTogether ? anyTrigger : tokenTrigger);
        bool runImage = config.EnableImageTruncation && (config.TruncateTogether ? anyTrigger : imageTrigger);

        List<LlmContextRun> current = [.. runs];

        if (runToken)
            current = TrimTokens(current, costs!, config.TokenTarget);

        if (runImage)
            current = TrimImages(current, config.ImageCountTarget);

        return current;
    }

    /// <summary>Reports whether either image trigger is exceeded.</summary>
    private static bool ImageTrigger(ImageStats stats, TruncationConfig config) =>
        stats.Count > config.ImageCountThreshold
        || stats.Bytes > (long)(config.ImageMbThreshold * BytesPerMegabyte);

    /// <summary>Sums the estimated cost over all items in the runs.</summary>
    private static long TotalCost(IReadOnlyList<LlmContextRun> runs, IReadOnlyDictionary<int, long> costs)
    {
        long total = 0;
        foreach (LlmContextRun run in runs)
            foreach (LlmContextItem item in run.Items)
                total += CostOf(costs, item);
        return total;
    }

    /// <summary>Reads an item's cost, falling back to the text-length estimate when the map carries nothing.</summary>
    private static long CostOf(IReadOnlyDictionary<int, long> costs, LlmContextItem item) =>
        costs.TryGetValue(item.Seq, out long cost) ? cost : FallbackItemCost(item);

    /// <summary>Attributes an estimated token cost to each item, keyed by the item's seq.</summary>
    /// <remarks>
    /// The InferenceCompleted events whose <c>input_tokens</c> is present are the estimating events, in seq order.
    /// Each estimating event closes a span: everything on the tape after the previous estimating event, up to and
    /// including its own seq. A span's cost is the difference between its estimating event's <c>input_tokens</c>
    /// and the previous estimating event's; the first span costs its own <c>input_tokens</c> (it includes the
    /// system prompt). Negative deltas clamp to zero. A span's cost is distributed across its items in
    /// proportion to per-item weight (text length, counting non-text parts as one unit). Items in no span,
    /// or in a zero-cost span, fall back to <see cref="FallbackItemCost"/>. Items before the first estimating
    /// event belong to its span, so they never fall back.
    /// </remarks>
    /// <param name="runs">The runs to attribute costs across.</param>
    /// <param name="inferenceCompleted">The InferenceCompleted events, in stream order.</param>
    /// <returns>The estimated cost per item, keyed by seq.</returns>
    private static IReadOnlyDictionary<int, long> EstimateItemCosts(
        IReadOnlyList<LlmContextRun> runs,
        IReadOnlyList<EventEnvelope> inferenceCompleted)
    {
        List<LlmContextItem> items = runs.SelectMany(run => run.Items).OrderBy(item => item.Seq).ToList();
        Dictionary<int, long> costs = new(items.Count);

        List<(long Seq, long Tokens)> spans = inferenceCompleted
            .Select(envelope => (Seq: envelope.Seq ?? long.MaxValue, Tokens: ReadInputTokens(envelope)))
            .Where(entry => entry.Tokens.HasValue)
            .Select(entry => (entry.Seq, entry.Tokens!.Value))
            .OrderBy(entry => entry.Seq)
            .ToList();

        if (spans.Count == 0)
        {
            foreach (LlmContextItem item in items)
                costs[item.Seq] = FallbackItemCost(item);
            return costs;
        }

        long previousTokens = 0;
        int itemIndex = 0;

        foreach ((long spanSeq, long tokens) in spans)
        {
            long delta = Math.Max(0, tokens - previousTokens);
            int spanStart = itemIndex;
            while (itemIndex < items.Count && items[itemIndex].Seq <= spanSeq)
                itemIndex++;

            AssignSpan(costs, items, spanStart, itemIndex - spanStart, delta);
            previousTokens = tokens;
        }

        for (; itemIndex < items.Count; itemIndex++)
            costs[items[itemIndex].Seq] = FallbackItemCost(items[itemIndex]);

        return costs;
    }

    /// <summary>Distributes a span's cost across its items proportionally to per-item weight.</summary>
    private static void AssignSpan(
        Dictionary<int, long> costs,
        IReadOnlyList<LlmContextItem> items,
        int start,
        int count,
        long delta)
    {
        if (count == 0)
            return;

        if (delta == 0)
        {
            for (int i = start; i < start + count; i++)
                costs[items[i].Seq] = FallbackItemCost(items[i]);
            return;
        }

        long totalWeight = 0;
        for (int i = start; i < start + count; i++)
            totalWeight += ItemWeight(items[i]);

        for (int i = start; i < start + count; i++)
            costs[items[i].Seq] = delta * ItemWeight(items[i]) / totalWeight;
    }

    /// <summary>The weight an item carries in span distribution: its text length, plus one unit per non-text part.</summary>
    private static long ItemWeight(LlmContextItem item)
    {
        long weight = 0;
        foreach (InferenceContentPart part in item.Content)
            weight += part.Entry.Text?.Length ?? 1;
        return Math.Max(1, weight);
    }

    /// <summary>The text length across the item's parts.</summary>
    private static long ItemTextLength(LlmContextItem item)
    {
        long length = 0;
        foreach (InferenceContentPart part in item.Content)
            length += part.Entry.Text?.Length ?? 0;
        return length;
    }

    /// <summary>Estimates an item's cost as the sum of its text parts' lengths divided by four.</summary>
    /// <param name="item">The item to estimate.</param>
    /// <returns>The estimated cost.</returns>
    private static long FallbackItemCost(LlmContextItem item) =>
        ItemTextLength(item) / 4;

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

    /// <summary>Drops items from the front until the estimated total is at most the target.</summary>
    /// <remarks>
    /// Items are dropped oldest-first, prefix-shaped, except that a drop never separates a tool call from its
    /// result: when the cut falls between them, the cut snaps forward to take the partner too. Dropping below
    /// <see cref="MinimumRecentItems"/> surviving items stops the trim, even when the target is unmet. Runs left
    /// with no items are dropped; a surviving run's <see cref="LlmContextRun.StartSeq"/> is recomputed.
    /// </remarks>
    /// <param name="runs">The runs to trim, in order.</param>
    /// <param name="costs">The estimated cost per item, keyed by seq. Items missing from the map are costed by <see cref="FallbackItemCost"/>.</param>
    /// <param name="tokenTarget">The estimated total to reduce the window to.</param>
    /// <returns>The surviving runs, in order.</returns>
    private static List<LlmContextRun> TrimTokens(
        IReadOnlyList<LlmContextRun> runs,
        IReadOnlyDictionary<int, long> costs,
        int tokenTarget)
    {
        List<LlmContextItem> flat = FlattenItems(runs);
        Dictionary<int, int> indexBySeq = BuildSeqIndex(flat);
        Dictionary<int, int> pairIndex = BuildPairIndex(runs);

        long remaining = 0;
        foreach (LlmContextItem item in flat)
            remaining += CostOf(costs, item);

        int remainingItems = flat.Count;
        HashSet<int> dropped = [];

        for (int i = 0; i < flat.Count && remaining > tokenTarget; i++)
        {
            LlmContextItem item = flat[i];
            if (dropped.Contains(item.Seq))
                continue;

            List<LlmContextItem> group = [item];
            if (pairIndex.TryGetValue(item.Seq, out int partnerSeq)
                && indexBySeq.TryGetValue(partnerSeq, out int partnerIndex)
                && partnerIndex >= i
                && !dropped.Contains(partnerSeq))
            {
                group.Add(flat[partnerIndex]);
            }

            if (remainingItems - group.Count < MinimumRecentItems)
                break;

            foreach (LlmContextItem member in group)
            {
                dropped.Add(member.Seq);
                remaining -= CostOf(costs, member);
            }
            remainingItems -= group.Count;
        }

        return ApplyItemDrop(runs, dropped, new Dictionary<int, LlmContextItem>());
    }

    /// <summary>Measures the images in the given runs.</summary>
    /// <param name="runs">The runs to measure.</param>
    /// <returns>The image count and the total image payload in bytes.</returns>
    private static ImageStats MeasureImages(IReadOnlyList<LlmContextRun> runs)
    {
        int count = 0;
        long bytes = 0;
        foreach (LlmContextRun run in runs)
        foreach (LlmContextItem item in run.Items)
        foreach (InferenceContentPart part in item.Content)
        {
            if (!IsImagePart(part))
                continue;
            count++;
            bytes += ImagePartBytes(part);
        }
        return new ImageStats(count, bytes);
    }

    /// <summary>Drops the oldest images until the image count is at most the target.</summary>
    /// <remarks>
    /// An image part in a message is dropped on its own; the message survives as text. A tool result carrying
    /// an image drops together with its tool call, correlated by tool call id, counting as its items toward
    /// the floor. A message whose last part was an image disappears with it. Never drops below
    /// <see cref="MinimumRecentItems"/> surviving items; when the floor stops the trim, the count may stay above target.
    /// </remarks>
    /// <param name="runs">The runs to trim, in order.</param>
    /// <param name="imageCountTarget">The image count to reduce the window to.</param>
    /// <returns>The surviving runs, in order.</returns>
    private static List<LlmContextRun> TrimImages(List<LlmContextRun> runs, int imageCountTarget)
    {
        List<LlmContextItem> flat = FlattenItems(runs);
        Dictionary<int, int> pairIndex = BuildPairIndex(runs);
        Dictionary<int, int> indexBySeq = BuildSeqIndex(flat);

        int imageCount = MeasureImages(runs).Count;
        int itemCount = flat.Count;
        HashSet<int> droppedItems = [];
        Dictionary<int, LlmContextItem> rewritten = [];

        foreach (LlmContextItem item in flat)
        {
            if (imageCount <= imageCountTarget)
                break;

            if (droppedItems.Contains(item.Seq))
                continue;

            bool isImageToolResult = item.Type == LlmContextItemTypes.ToolResult && item.Content.Any(IsImagePart);
            if (isImageToolResult)
            {
                int pairSize = 1 + (pairIndex.TryGetValue(item.Seq, out int partnerSeq) && !droppedItems.Contains(partnerSeq) ? 1 : 0);
                if (itemCount - pairSize < MinimumRecentItems)
                    break;

                droppedItems.Add(item.Seq);
                itemCount -= 1;
                imageCount -= item.Content.Count(IsImagePart);

                if (pairIndex.TryGetValue(item.Seq, out int resultPartner)
                    && indexBySeq.TryGetValue(resultPartner, out int partnerIndex)
                    && !droppedItems.Contains(resultPartner))
                {
                    LlmContextItem partner = flat[partnerIndex];
                    droppedItems.Add(partner.Seq);
                    itemCount -= 1;
                    imageCount -= partner.Content.Count(IsImagePart);
                }
                continue;
            }

            List<InferenceContentPart> kept = [.. item.Content];
            int removed = 0;
            while (imageCount - removed > imageCountTarget)
            {
                int imageIndex = kept.FindIndex(IsImagePart);
                if (imageIndex < 0)
                    break;
                // Removing the item's last part empties the item; the floor vetoes that.
                if (kept.Count == 1 && itemCount - 1 < MinimumRecentItems)
                    break;

                kept.RemoveAt(imageIndex);
                removed++;
            }

            if (removed > 0)
            {
                imageCount -= removed;
                if (kept.Count == 0)
                {
                    droppedItems.Add(item.Seq);
                    itemCount -= 1;
                }
                else
                {
                    rewritten[item.Seq] = new LlmContextItem
                    {
                        Type = item.Type,
                        Seq = item.Seq,
                        Content = kept,
                        LoopIteration = item.LoopIteration,
                        Properties = item.Properties
                    };
                }
            }
        }

        return ApplyItemDrop(runs, droppedItems, rewritten);
    }

    /// <summary>Applies the recorded drops and item rewrites, dropping empty runs and recomputing <see cref="LlmContextRun.StartSeq"/>.</summary>
    private static List<LlmContextRun> ApplyItemDrop(
        IReadOnlyList<LlmContextRun> runs,
        IReadOnlySet<int> droppedSeqs,
        IReadOnlyDictionary<int, LlmContextItem> rewritten)
    {
        List<IReadOnlyList<LlmContextItem>> itemsByRun = [];
        foreach (LlmContextRun run in runs)
        {
            List<LlmContextItem> items = [];
            foreach (LlmContextItem item in run.Items)
            {
                if (droppedSeqs.Contains(item.Seq))
                    continue;
                items.Add(rewritten.TryGetValue(item.Seq, out LlmContextItem? replacement) ? replacement : item);
            }
            itemsByRun.Add(items);
        }

        return RebuildRuns(runs, itemsByRun);
    }

    /// <summary>Rebuilds the run list: drops runs left with no items, recomputes <see cref="LlmContextRun.StartSeq"/>.</summary>
    /// <remarks>Takes one item list per original run, in run order, holding the items that survive that run. Run identity is preserved for surviving runs.</remarks>
    /// <param name="runs">The original runs, in order.</param>
    /// <param name="itemsByRun">The surviving items per original run, in the runs' order.</param>
    /// <returns>The rebuilt runs, in order.</returns>
    private static List<LlmContextRun> RebuildRuns(
        IReadOnlyList<LlmContextRun> runs,
        IReadOnlyList<IReadOnlyList<LlmContextItem>> itemsByRun)
    {
        List<LlmContextRun> rebuilt = [];
        for (int i = 0; i < runs.Count; i++)
        {
            IReadOnlyList<LlmContextItem> items = itemsByRun[i];
            if (items.Count == 0)
                continue;

            rebuilt.Add(new LlmContextRun
            {
                RunId = runs[i].RunId,
                StartSeq = items[0].Seq,
                Items = items
            });
        }
        return rebuilt;
    }

    /// <summary>Flattens the runs into one ordered list of items.</summary>
    private static List<LlmContextItem> FlattenItems(IReadOnlyList<LlmContextRun> runs)
    {
        List<LlmContextItem> flat = [];
        foreach (LlmContextRun run in runs)
            flat.AddRange(run.Items);
        return flat;
    }

    /// <summary>Maps each item's seq to its index in the flattened list.</summary>
    private static Dictionary<int, int> BuildSeqIndex(IReadOnlyList<LlmContextItem> flat)
    {
        Dictionary<int, int> index = new(flat.Count);
        for (int i = 0; i < flat.Count; i++)
            index[flat[i].Seq] = i;
        return index;
    }

    /// <summary>Builds the bidirectional seq mapping between tool calls and their results.</summary>
    /// <remarks>Pairs correlate on the items' <c>tool_call_id</c> properties. Unpaired halves are absent from the map.</remarks>
    /// <param name="runs">The runs to index.</param>
    /// <returns>Each paired call seq maps to its result seq and vice versa.</returns>
    private static Dictionary<int, int> BuildPairIndex(IReadOnlyList<LlmContextRun> runs)
    {
        Dictionary<string, int> callSeqs = [];
        Dictionary<string, int> resultSeqs = [];

        foreach (LlmContextRun run in runs)
        foreach (LlmContextItem item in run.Items)
        {
            string? callId = ReadToolCallId(item);
            if (callId is null)
                continue;

            if (item.Type == LlmContextItemTypes.ToolCall)
                callSeqs[callId] = item.Seq;
            else if (item.Type == LlmContextItemTypes.ToolResult)
                resultSeqs[callId] = item.Seq;
        }

        Dictionary<int, int> pairs = [];
        foreach ((string callId, int callSeq) in callSeqs)
        {
            if (!resultSeqs.TryGetValue(callId, out int resultSeq))
                continue;
            pairs[callSeq] = resultSeq;
            pairs[resultSeq] = callSeq;
        }
        return pairs;
    }

    /// <summary>Reads the <c>tool_call_id</c> from an item's properties, tolerating string and JSON-element values.</summary>
    private static string? ReadToolCallId(LlmContextItem item)
    {
        if (item.Properties is null || !item.Properties.TryGetValue(EventDataFields.ToolCallId, out object? value))
            return null;

        return value switch
        {
            string id => id,
            JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
            _ => null
        };
    }

    /// <summary>Reports whether a content part is an image.</summary>
    /// <param name="part">The part to check.</param>
    /// <returns>True when the part's media type is <see cref="MediaType.Image"/>.</returns>
    private static bool IsImagePart(InferenceContentPart part) =>
        part.Entry.ContentInfo.MediaType == MediaType.Image;

    /// <summary>Measures an image part's payload size in bytes.</summary>
    /// <remarks>The part's byte length. A part with no bytes contributes zero; image parts carry bytes in practice.</remarks>
    /// <param name="part">The image part to measure.</param>
    /// <returns>The payload size in bytes.</returns>
    private static long ImagePartBytes(InferenceContentPart part) =>
        part.Entry.Bytes?.Length ?? 0;

    /// <summary>The image count and total payload size of a set of runs.</summary>
    /// <param name="Count">The number of image parts, counting a tool result's images once each.</param>
    /// <param name="Bytes">The total payload of those images, in bytes.</param>
    private readonly record struct ImageStats(int Count, long Bytes);
}
