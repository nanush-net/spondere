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
/// configured target. Drops are oldest-first and prefix-shaped, with two extensions: a drop never separates a
/// tool call from its result — when the cut falls between them, the cut snaps forward to take the partner too;
/// and the cut never crosses the anchor, the newest user input item in the window — the anchor and everything
/// after it survive, so the request never reaches the provider without the user's message. Items without a seq
/// (injected turns) sit after every taped item in window order and are dropped only when the window holds no
/// user input at all.
/// Image truncation runs on the surviving items and drops the oldest images first: an image message part is
/// dropped on its own (the message survives as text), and a tool result carrying an image drops together
/// with its tool call. The anchor item is left intact.
/// Both trims respect the same floor: at least <see cref="MinimumRecentItems"/> items always survive, tool
/// call and result counting as items. The floor is global across the whole window — never per run. Runs left
/// with no items are dropped from the window; a surviving run's <see cref="LlmContextRun.StartSeq"/> is recomputed
/// from its first surviving item.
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
    /// The token trigger estimates the current window as the latest <c>input_tokens</c> reading plus the
    /// estimated cost of the items that arrived after it — never a sum of historical deltas, which double
    /// counts when usage dips and regrows.
    /// </remarks>
    /// <param name="runs">The runs the forward walk produced, in order.</param>
    /// <param name="inferenceCompleted">The InferenceCompleted events read alongside the content-bearing events, in stream order. Used for per-item token estimation.</param>
    /// <param name="config">The truncation settings.</param>
    /// <returns>The surviving runs and what the trim did, for the caller to report.</returns>
    public static TruncationOutcome Apply(
        IReadOnlyList<LlmContextRun> runs,
        IReadOnlyList<EventEnvelope> inferenceCompleted,
        TruncationConfig config)
    {
        if (!config.EnableTokenTruncation && !config.EnableImageTruncation)
            return new TruncationOutcome(runs, TruncationTrigger.None, 0, 0, 0, 0, false, string.Empty);

        List<ItemRef> flat = Flatten(runs);
        int? anchor = AnchorIndex(flat);

        bool tokenTrigger = config.EnableTokenTruncation
            && EstimateCurrentSize(flat, inferenceCompleted) > config.TokenThreshold;
        bool imageTrigger = config.EnableImageTruncation && ImageTrigger(MeasureImages(flat), config);

        bool anyTrigger = tokenTrigger || imageTrigger;
        bool runToken = config.EnableTokenTruncation && (config.TruncateTogether ? anyTrigger : tokenTrigger);
        bool runImage = config.EnableImageTruncation && (config.TruncateTogether ? anyTrigger : imageTrigger);

        TruncationTrigger trigger = (runToken, runImage) switch
        {
            (true, true) => TruncationTrigger.TokenAndImage,
            (true, false) => TruncationTrigger.Token,
            (false, true) => TruncationTrigger.Image,
            _ => TruncationTrigger.None,
        };

        if (trigger == TruncationTrigger.None)
            return new TruncationOutcome(runs, TruncationTrigger.None, 0, 0, 0, 0, false, string.Empty);

        long[] costs = EstimateItemCosts(flat, inferenceCompleted);
        long tokensBefore = Sum(costs);
        HashSet<int> dropped;
        Dictionary<int, LlmContextItem> rewritten = [];
        FloorTracker floor = new();

        if (runToken)
            dropped = TrimTokens(runs, flat, costs, config.TokenTarget, anchor, floor);
        else
            dropped = [];

        int imagesBefore = MeasureImages(flat).Count;

        if (runImage)
        {
            HashSet<int> imageDropped = TrimImages(runs, flat, dropped, rewritten, config.ImageCountTarget, anchor, floor);
            dropped.UnionWith(imageDropped);
        }

        long tokensAfter = SumSurvivors(costs, dropped);
        int imagesAfter = CountImages(flat, dropped, rewritten);
        string range = SeqRange.Format(dropped
            .Select(index => flat[index].Item.Seq)
            .OfType<int>());

        List<LlmContextRun> survivors = RebuildRuns(runs, flat, dropped, rewritten);

        return new TruncationOutcome(
            survivors,
            trigger,
            dropped.Count,
            imagesBefore - imagesAfter,
            tokensBefore,
            tokensAfter,
            floor.Vetoed,
            range);
    }

    /// <summary>Finds the window's anchor: the index of the newest user input item, or null when there is none.</summary>
    private static int? AnchorIndex(IReadOnlyList<ItemRef> flat)
    {
        int? anchor = null;
        for (int i = 0; i < flat.Count; i++)
            if (flat[i].Item.Type == LlmContextItemTypes.UserInput)
                anchor = i;
        return anchor;
    }

    /// <summary>Estimates the current window size from the latest reading plus the growth after it.</summary>
    /// <remarks>
    /// The latest estimating event's <c>input_tokens</c> is the last measured size of the window. Items after
    /// it — including injected items with no seq — are added at the <see cref="FallbackItemCost"/> rate. With no
    /// estimating event, the whole window falls back to that rate. Used for the trigger, so the estimate never
    /// counts a span twice.
    /// </remarks>
    private static long EstimateCurrentSize(
        IReadOnlyList<ItemRef> flat,
        IReadOnlyList<EventEnvelope> inferenceCompleted)
    {
        long latestTokens = -1;
        long latestSeq = -1;
        foreach (EventEnvelope envelope in inferenceCompleted)
        {
            long? tokens = ReadInputTokens(envelope);
            if (tokens is null)
                continue;
            long seq = envelope.Seq ?? long.MaxValue;
            if (seq >= latestSeq)
            {
                latestSeq = seq;
                latestTokens = tokens.Value;
            }
        }

        long estimate = latestTokens < 0 ? 0 : latestTokens;
        foreach (ItemRef entry in flat)
        {
            if (entry.Item.Seq is null || entry.Item.Seq > latestSeq)
                estimate += FallbackItemCost(entry.Item);
        }
        return estimate;
    }

    /// <summary>Reports whether either image trigger is exceeded.</summary>
    private static bool ImageTrigger(ImageStats stats, TruncationConfig config) =>
        stats.Count > config.ImageCountThreshold
        || stats.Bytes > (long)(config.ImageMbThreshold * BytesPerMegabyte);

    /// <summary>Sums the estimate over all items.</summary>
    private static long Sum(IReadOnlyList<long> costs)
    {
        long total = 0;
        foreach (long cost in costs)
            total += cost;
        return total;
    }

    /// <summary>Sums the estimate over the items not in the dropped set.</summary>
    private static long SumSurvivors(IReadOnlyList<long> costs, HashSet<int> dropped)
    {
        long total = 0;
        for (int i = 0; i < costs.Count; i++)
            if (!dropped.Contains(i))
                total += costs[i];
        return total;
    }

    /// <summary>Attributes an estimated token cost to each item, aligned with the flattened item order.</summary>
    /// <remarks>
    /// The InferenceCompleted events whose <c>input_tokens</c> is present are the estimating events, in seq order.
    /// Each estimating event closes a span: everything on the tape after the previous estimating event, up to and
    /// including its own seq. A span's cost is the difference between its estimating event's <c>input_tokens</c>
    /// and the previous estimating event's; the first span costs its own <c>input_tokens</c> (it includes the
    /// system prompt). Negative deltas clamp to zero. A span's cost is distributed across its items in
    /// proportion to per-item weight (text length, counting non-text parts as one unit). Items with no seq,
    /// items in no span, and items in a zero-cost span fall back to <see cref="FallbackItemCost"/>.
    /// </remarks>
    private static long[] EstimateItemCosts(
        IReadOnlyList<ItemRef> flat,
        IReadOnlyList<EventEnvelope> inferenceCompleted)
    {
        long[] costs = new long[flat.Count];

        List<(long Seq, long Tokens)> spans = inferenceCompleted
            .Select(envelope => (Seq: envelope.Seq ?? long.MaxValue, Tokens: ReadInputTokens(envelope)))
            .Where(entry => entry.Tokens.HasValue)
            .Select(entry => (entry.Seq, entry.Tokens!.Value))
            .OrderBy(entry => entry.Seq)
            .ToList();

        if (spans.Count == 0)
        {
            for (int i = 0; i < flat.Count; i++)
                costs[i] = FallbackItemCost(flat[i].Item);
            return costs;
        }

        // Items with no seq cost the fallback; everything with a seq is assigned to a span.
        for (int i = 0; i < flat.Count; i++)
            if (flat[i].Item.Seq is null)
                costs[i] = FallbackItemCost(flat[i].Item);

        long previousTokens = 0;
        int itemIndex = 0;

        foreach ((long spanSeq, long tokens) in spans)
        {
            long delta = Math.Max(0, tokens - previousTokens);
            List<int> spanMembers = [];
            while (itemIndex < flat.Count)
            {
                if (flat[itemIndex].Item.Seq is int seq)
                {
                    if (seq > spanSeq)
                        break;
                    spanMembers.Add(itemIndex);
                }
                // Items without a seq carry no position on the tape; they keep the fallback cost assigned above
                // and do not join any span.
                itemIndex++;
            }

            if (spanMembers.Count > 0)
                AssignSpan(costs, flat, spanMembers, delta);
            previousTokens = tokens;
        }

        for (; itemIndex < flat.Count; itemIndex++)
            if (flat[itemIndex].Item.Seq is not null)
                costs[itemIndex] = FallbackItemCost(flat[itemIndex].Item);

        return costs;
    }

    /// <summary>Distributes a span's cost across its items proportionally to per-item weight.</summary>
    private static void AssignSpan(
        long[] costs,
        IReadOnlyList<ItemRef> flat,
        IReadOnlyList<int> members,
        long delta)
    {
        if (delta == 0)
        {
            foreach (int i in members)
                costs[i] = FallbackItemCost(flat[i].Item);
            return;
        }

        long totalWeight = 0;
        foreach (int i in members)
            totalWeight += ItemWeight(flat[i].Item);

        foreach (int i in members)
            costs[i] = delta * ItemWeight(flat[i].Item) / totalWeight;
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
    /// Items are dropped oldest-first, prefix-shaped, with two boundaries: a drop never separates a tool call
    /// from its result — when the cut falls between them, the cut snaps forward to take the partner too — and
    /// the cut never crosses the anchor, the index of the newest user input item; the anchor and everything
    /// after it survive. Dropping below <see cref="MinimumRecentItems"/> surviving items stops the trim, even
    /// when the target is unmet. A pair group reaching past the anchor is not dropped either; the trim stops
    /// there without recording a floor veto, since the anchor, not the floor, stopped it.
    /// </remarks>
    private static HashSet<int> TrimTokens(
        IReadOnlyList<LlmContextRun> runs,
        IReadOnlyList<ItemRef> flat,
        IReadOnlyList<long> costs,
        int tokenTarget,
        int? anchor,
        FloorTracker floor)
    {
        Dictionary<int, int> indexBySeq = BuildSeqIndex(flat);
        Dictionary<int, int> pairIndex = BuildPairIndex(flat);

        long remaining = 0;
        foreach (long cost in costs)
            remaining += cost;

        int remainingItems = flat.Count;
        HashSet<int> dropped = [];

        for (int i = 0; i < flat.Count && remaining > tokenTarget; i++)
        {
            if (dropped.Contains(i))
                continue;

            List<int> group = [i];
            if (flat[i].Item.Seq is int seq
                && pairIndex.TryGetValue(seq, out int partnerSeq)
                && indexBySeq.TryGetValue(partnerSeq, out int partnerIndex)
                && partnerIndex >= i
                && !dropped.Contains(partnerIndex))
            {
                group.Add(partnerIndex);
            }

            if (anchor is int boundary && group.Max() >= boundary)
                break;

            if (remainingItems - group.Count < MinimumRecentItems)
            {
                floor.Vetoed = true;
                break;
            }

            foreach (int member in group)
            {
                dropped.Add(member);
                remaining -= costs[member];
            }
            remainingItems -= group.Count;
        }

        return dropped;
    }

    /// <summary>Measures the images in the flattened window.</summary>
    private static ImageStats MeasureImages(IReadOnlyList<ItemRef> flat)
    {
        int count = 0;
        long bytes = 0;
        foreach (ItemRef entry in flat)
        foreach (InferenceContentPart part in entry.Item.Content)
        {
            if (!IsImagePart(part))
                continue;
            count++;
            bytes += ImagePartBytes(part);
        }
        return new ImageStats(count, bytes);
    }

    /// <summary>Counts the image parts left in the window after drops and rewrites.</summary>
    private static int CountImages(
        IReadOnlyList<ItemRef> flat,
        HashSet<int> dropped,
        IReadOnlyDictionary<int, LlmContextItem> rewritten)
    {
        int count = 0;
        for (int i = 0; i < flat.Count; i++)
        {
            if (dropped.Contains(i))
                continue;
            LlmContextItem item = rewritten.TryGetValue(i, out LlmContextItem? replacement) ? replacement : flat[i].Item;
            count += item.Content.Count(IsImagePart);
        }
        return count;
    }

    /// <summary>Drops the oldest images until the image count is at most the target.</summary>
    /// <remarks>
    /// An image part in a message is dropped on its own; the message survives as text. A tool result carrying
    /// an image drops together with its tool call, correlated by tool call id, counting as its items toward
    /// the floor. A message whose last part was an image disappears with it. The anchor item keeps all its
    /// parts. Never drops below <see cref="MinimumRecentItems"/> surviving items; when the floor stops the
    /// trim, the count may stay above target.
    /// </remarks>
    private static HashSet<int> TrimImages(
        IReadOnlyList<LlmContextRun> runs,
        IReadOnlyList<ItemRef> flat,
        HashSet<int> dropped,
        Dictionary<int, LlmContextItem> rewritten,
        int imageCountTarget,
        int? anchor,
        FloorTracker floor)
    {
        Dictionary<int, int> pairIndex = BuildPairIndex(flat);
        Dictionary<int, int> indexBySeq = BuildSeqIndex(flat);

        int imageCount = 0;
        for (int i = 0; i < flat.Count; i++)
            if (!dropped.Contains(i))
                imageCount += flat[i].Item.Content.Count(IsImagePart);

        int itemCount = flat.Count - dropped.Count;
        HashSet<int> removed = [];

        for (int i = 0; i < flat.Count; i++)
        {
            if (imageCount <= imageCountTarget)
                break;

            if (dropped.Contains(i) || removed.Contains(i) || anchor == i)
                continue;

            LlmContextItem item = rewritten.TryGetValue(i, out LlmContextItem? current) ? current : flat[i].Item;

            bool isImageToolResult = item.Type == LlmContextItemTypes.ToolResult && item.Content.Any(IsImagePart);
            if (isImageToolResult)
            {
                int pairSize = 1;
                int partnerIndex = -1;
                if (item.Seq is int seq && pairIndex.TryGetValue(seq, out int partnerSeq)
                    && indexBySeq.TryGetValue(partnerSeq, out int pi) && !dropped.Contains(pi))
                {
                    pairSize = 2;
                    partnerIndex = pi;
                }

                if (itemCount - pairSize < MinimumRecentItems)
                {
                    floor.Vetoed = true;
                    break;
                }

                dropped.Add(i);
                removed.Add(i);
                itemCount -= 1;
                imageCount -= item.Content.Count(IsImagePart);

                if (partnerIndex >= 0)
                {
                    dropped.Add(partnerIndex);
                    removed.Add(partnerIndex);
                    itemCount -= 1;
                    imageCount -= flat[partnerIndex].Item.Content.Count(IsImagePart);
                }
                continue;
            }

            List<InferenceContentPart> kept = [.. item.Content];
            int removedParts = 0;
            while (imageCount - removedParts > imageCountTarget)
            {
                int imageIndex = kept.FindIndex(IsImagePart);
                if (imageIndex < 0)
                    break;
                // Removing the item's last part empties the item; the floor vetoes that.
                if (kept.Count == 1 && itemCount - 1 < MinimumRecentItems)
                {
                    floor.Vetoed = true;
                    break;
                }

                kept.RemoveAt(imageIndex);
                removedParts++;
            }

            if (removedParts > 0)
            {
                imageCount -= removedParts;
                if (kept.Count == 0)
                {
                    dropped.Add(i);
                    removed.Add(i);
                    itemCount -= 1;
                }
                else
                {
                    rewritten[i] = new LlmContextItem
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

        return removed;
    }

    /// <summary>Builds the surviving runs from the flat drop set: drops removed items, drops empty runs, recomputes <see cref="LlmContextRun.StartSeq"/>.</summary>
    private static List<LlmContextRun> RebuildRuns(
        IReadOnlyList<LlmContextRun> runs,
        IReadOnlyList<ItemRef> flat,
        HashSet<int> dropped,
        Dictionary<int, LlmContextItem> rewritten)
    {
        List<LlmContextItem>[] survivors = runs.Select(_ => new List<LlmContextItem>()).ToArray();
        for (int i = 0; i < flat.Count; i++)
        {
            if (dropped.Contains(i))
                continue;
            ItemRef entry = flat[i];
            survivors[entry.RunIndex].Add(rewritten.TryGetValue(i, out LlmContextItem? replacement) ? replacement : entry.Item);
        }

        List<LlmContextRun> rebuilt = [];
        for (int i = 0; i < runs.Count; i++)
        {
            List<LlmContextItem> items = survivors[i];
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

    /// <summary>Flattens the runs into one window-ordered list of item references.</summary>
    private static List<ItemRef> Flatten(IReadOnlyList<LlmContextRun> runs)
    {
        List<ItemRef> flat = [];
        for (int runIndex = 0; runIndex < runs.Count; runIndex++)
            foreach (LlmContextItem item in runs[runIndex].Items)
                flat.Add(new ItemRef(runIndex, item));
        return flat;
    }

    /// <summary>Maps each taped item's seq to its index in the flattened list. Items without a seq are absent.</summary>
    private static Dictionary<int, int> BuildSeqIndex(IReadOnlyList<ItemRef> flat)
    {
        Dictionary<int, int> index = [];
        for (int i = 0; i < flat.Count; i++)
            if (flat[i].Item.Seq is int seq)
                index[seq] = i;
        return index;
    }

    /// <summary>Builds the bidirectional seq mapping between tool calls and their results.</summary>
    /// <remarks>Pairs correlate on the items' <c>tool_call_id</c> properties, and only pair when both halves carry a seq. Unpaired halves are absent from the map.</remarks>
    private static Dictionary<int, int> BuildPairIndex(IReadOnlyList<ItemRef> flat)
    {
        Dictionary<string, int> callIndexes = [];
        Dictionary<string, int> resultIndexes = [];

        foreach (ItemRef entry in flat)
        {
            if (entry.Item.Seq is not int seq)
                continue;

            string? callId = ReadToolCallId(entry.Item);
            if (callId is null)
                continue;

            if (entry.Item.Type == LlmContextItemTypes.ToolCall)
                callIndexes[callId] = seq;
            else if (entry.Item.Type == LlmContextItemTypes.ToolResult)
                resultIndexes[callId] = seq;
        }

        Dictionary<int, int> pairs = [];
        foreach ((string callId, int callSeq) in callIndexes)
        {
            if (!resultIndexes.TryGetValue(callId, out int resultSeq))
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
    private static bool IsImagePart(InferenceContentPart part) =>
        part.Entry.ContentInfo.MediaType == MediaType.Image;

    /// <summary>Measures an image part's payload size in bytes.</summary>
    /// <remarks>The part's byte length. A part with no bytes contributes zero; image parts carry bytes in practice.</remarks>
    private static long ImagePartBytes(InferenceContentPart part) =>
        part.Entry.Bytes?.Length ?? 0;

    /// <summary>One item in the flattened window, tagged with its run and position.</summary>
    /// <param name="RunIndex">The index of the run in the flattened run list.</param>
    /// <param name="Item">The item.</param>
    private readonly record struct ItemRef(int RunIndex, LlmContextItem Item);

    /// <summary>The outcome of a trim pass, for the caller to report.</summary>
    /// <param name="Runs">The surviving runs, in order.</param>
    /// <param name="Trigger">Which triggers fired.</param>
    /// <param name="ItemsDropped">The number of items removed from the window.</param>
    /// <param name="ImagesDropped">The number of image parts removed from the window.</param>
    /// <param name="TokensBefore">The estimated token cost of the window before trimming, summed over its items.</param>
    /// <param name="TokensAfter">The estimated token cost of the window after trimming, summed over its surviving items.</param>
    /// <param name="FloorReached">Whether the minimum-recent-items floor vetoed at least one drop.</param>
    /// <param name="Range">The compact seq range of the dropped items (for example "12,40-47,150"), or empty when no taped item was dropped.</param>
    internal sealed record TruncationOutcome(
        IReadOnlyList<LlmContextRun> Runs,
        TruncationTrigger Trigger,
        int ItemsDropped,
        int ImagesDropped,
        long TokensBefore,
        long TokensAfter,
        bool FloorReached,
        string Range)
    {
        /// <summary>Whether any trigger fired and the trim did work.</summary>
        public bool Triggered => Trigger != TruncationTrigger.None;

        /// <summary>The trigger name for the tape: <c>token</c>, <c>image</c>, or <c>token+image</c>.</summary>
        public string TriggerName => Trigger switch
        {
            TruncationTrigger.Token => "token",
            TruncationTrigger.Image => "image",
            TruncationTrigger.TokenAndImage => "token+image",
            _ => "none",
        };
    }

    /// <summary>Which trigger or combination of triggers fired.</summary>
    internal enum TruncationTrigger
    {
        /// <summary>No trigger fired; the window is unchanged.</summary>
        None,

        /// <summary>Only the token trigger fired.</summary>
        Token,

        /// <summary>Only the image trigger fired.</summary>
        Image,

        /// <summary>Both triggers fired (or one fired in coupled mode).</summary>
        TokenAndImage,
    }

    /// <summary>The image count and total payload size of a set of runs.</summary>
    /// <param name="Count">The number of image parts, counting a tool result's images once each.</param>
    /// <param name="Bytes">The total payload of those images, in bytes.</param>
    private readonly record struct ImageStats(int Count, long Bytes);

    /// <summary>Tracks whether the minimum-recent-items floor vetoed a drop during this pass.</summary>
    private sealed class FloorTracker
    {
        /// <summary>True once any floor veto has occurred.</summary>
        public bool Vetoed { get; set; }
    }
}
