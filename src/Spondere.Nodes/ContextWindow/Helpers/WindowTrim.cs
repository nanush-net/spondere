using System.Text.Json;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.ContextWindow.Helpers;

/// <summary>The trim rules shared by the removal strategies: pair snap, anchor, floor, oldest-first.</summary>
/// <remarks>
/// A cut never separates a tool call from its result. When it falls between them, it snaps forward to take the
/// partner too. A cut never crosses the anchor, the newest user input item. Neither trim drops the window below
/// <see cref="MinimumRecentItems"/> surviving items, counted across the whole window. Removed costs are subtracted
/// from the window's carried sizes. No transform re-measures.
/// </remarks>
internal static class WindowTrim
{
    /// <summary>The minimum number of items every trim must leave in the window. Counts tool calls and results.</summary>
    internal const int MinimumRecentItems = 4;

    /// <summary>Flattens the runs into one window-ordered list tagged with the run each item came from.</summary>
    /// <param name="context">The window to flatten.</param>
    /// <returns>The flattened items, in window order.</returns>
    internal static List<FlatItem> FlattenWindow(LlmContext context)
    {
        List<FlatItem> flat = [];
        for (int runIndex = 0; runIndex < context.Runs.Count; runIndex++)
            foreach (LlmContextItem item in context.Runs[runIndex].Items)
                flat.Add(new FlatItem(runIndex, item));
        return flat;
    }

    /// <summary>Finds the newest user input item in the window.</summary>
    /// <param name="flat">The flattened window.</param>
    /// <returns>The anchor index, or null when the window holds no user input.</returns>
    internal static int? FindAnchorIndex(IReadOnlyList<FlatItem> flat)
    {
        int? anchor = null;
        for (int i = 0; i < flat.Count; i++)
            if (flat[i].Item.Type == LlmContextItemTypes.UserInput)
                anchor = i;
        return anchor;
    }

    /// <summary>Reads the cost the walk attributed to an item.</summary>
    /// <param name="item">The item to cost.</param>
    /// <returns>The item's token cost.</returns>
    internal static long ReadItemTokenCost(LlmContextItem item) => item.TokenCost;

    /// <summary>Drops items from the front until the window is at or below the target.</summary>
    /// <remarks>
    /// Oldest first. A cut between a tool call and its result snaps forward to take the partner.
    /// The cut never crosses the anchor. The floor vetoes dropping below <see cref="MinimumRecentItems"/> surviving items.
    /// Dropping stops when the remaining item cost is at or below <paramref name="tokenTarget"/> minus the window's
    /// overhead, where the overhead is the window's measured size minus the item costs, clamped at zero. The
    /// overhead rides on the measured size but no item drop removes it, so stopping at the raw target would leave
    /// the window over target. Before the first provider report the window size is the item-cost sum, the overhead
    /// is zero, and the stop coincides with the raw target.
    /// </remarks>
    /// <param name="flat">The flattened window.</param>
    /// <param name="costs">The cost of each flattened item, aligned by index.</param>
    /// <param name="windowSize">The window's measured token count, used to derive the overhead; the stop rule targets the window, not the item mass.</param>
    /// <param name="tokenTarget">The token size to reduce to.</param>
    /// <param name="anchor">The anchor index, or null when the window holds no user input.</param>
    /// <param name="indexes">The seq and pair indexes over the flattened window.</param>
    /// <param name="floor">The floor tracker to record a veto on.</param>
    /// <returns>The dropped indices and the token cost they carried.</returns>
    internal static TokenTrimResult DropItemsToTokenTarget(
        IReadOnlyList<FlatItem> flat,
        IReadOnlyList<long> costs,
        long windowSize,
        long tokenTarget,
        int? anchor,
        ItemIndexes indexes,
        FloorTracker floor)
    {
        Dictionary<int, int> indexBySeq = indexes.BySeq;
        Dictionary<int, int> pairIndex = indexes.Pairs;

        long itemSum = 0;
        foreach (long cost in costs)
            itemSum += cost;

        long overhead = Math.Max(0L, windowSize - itemSum);
        long stopAt = tokenTarget - overhead;
        long remaining = itemSum;

        int remainingItems = flat.Count;
        HashSet<int> dropped = [];
        long tokensRemoved = 0;

        for (int i = 0; i < flat.Count && remaining > stopAt; i++)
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
                tokensRemoved += costs[member];
            }
            remainingItems -= group.Count;
        }

        return new TokenTrimResult(dropped, tokensRemoved);
    }

    /// <summary>Strips image parts and drops image-bearing items until the window holds at most the target.</summary>
    /// <remarks>
    /// An image part in a message is stripped and the message survives as text. An image-bearing tool result drops
    /// together with its tool call. The anchor keeps its parts. The floor vetoes emptying an item below
    /// <see cref="MinimumRecentItems"/> surviving items. Mutates <paramref name="rewritten"/> in place. Part shares
    /// weigh by estimate, the same weighting the walk uses when it strips parts.
    /// </remarks>
    /// <param name="flat">The flattened window.</param>
    /// <param name="rewritten">The items rewritten by part removal, by flat index. Mutated in place.</param>
    /// <param name="imageCountTarget">The image count to reduce to.</param>
    /// <param name="anchor">The anchor index, or null when the window holds no user input.</param>
    /// <param name="indexes">The seq and pair indexes over the flattened window.</param>
    /// <param name="floor">The floor tracker to record a veto on.</param>
    /// <param name="costs">The cost of each flattened item, aligned by index.</param>
    /// <returns>The dropped indices, the part removals, the token cost removed, and the image count removed.</returns>
    internal static ImageTrimResult DropImagesToImageTarget(
        IReadOnlyList<FlatItem> flat,
        Dictionary<int, LlmContextItem> rewritten,
        int imageCountTarget,
        int? anchor,
        ItemIndexes indexes,
        FloorTracker floor,
        IReadOnlyList<long> costs)
    {
        Dictionary<int, int> pairIndex = indexes.Pairs;
        Dictionary<int, int> indexBySeq = indexes.BySeq;

        long[] remainingCost = (long[])costs.ToArray();
        int[] remainingImages = new int[flat.Count];
        int imageCount = 0;
        for (int i = 0; i < flat.Count; i++)
        {
            remainingImages[i] = ContextEstimates.CountImages(flat[i].Item);
            imageCount += remainingImages[i];
        }

        HashSet<int> dropped = [];
        long tokensRemoved = 0;
        int imagesRemoved = 0;
        List<SupersedePartRemoval> partRemovals = [];

        void DropItemAt(int index)
        {
            dropped.Add(index);
            tokensRemoved += remainingCost[index];
            imagesRemoved += remainingImages[index];
            imageCount -= remainingImages[index];
            remainingCost[index] = 0;
            remainingImages[index] = 0;
        }

        for (int i = 0; i < flat.Count; i++)
        {
            if (imageCount <= imageCountTarget)
                break;

            if (dropped.Contains(i) || anchor == i)
                continue;

            LlmContextItem item = rewritten.TryGetValue(i, out LlmContextItem? current) ? current : flat[i].Item;

            bool isImageToolResult = item.Type == LlmContextItemTypes.ToolResult
                && item.Content.Any(ContextEstimates.IsImagePart);
            if (isImageToolResult)
            {
                int pairSize = 1;
                int partnerIndex = -1;
                if (item.Seq is int seq && pairIndex.TryGetValue(seq, out int partnerSeq)
                    && indexBySeq.TryGetValue(partnerSeq, out int partnerI) && !dropped.Contains(partnerI))
                {
                    pairSize = 2;
                    partnerIndex = partnerI;
                }

                if (flat.Count - dropped.Count - pairSize < MinimumRecentItems)
                {
                    floor.Vetoed = true;
                    break;
                }

                DropItemAt(i);
                if (partnerIndex >= 0)
                    DropItemAt(partnerIndex);
                continue;
            }

            List<InferenceContentPart> kept = [.. item.Content];
            List<string> removedRefs = [];
            long removedEstimate = 0;
            long itemEstimate = item.Content.Sum(ContextEstimates.EstimatePartCost);
            int removedParts = 0;

            while (imageCount - removedParts > imageCountTarget)
            {
                int imageIndex = -1;
                for (int j = 0; j < kept.Count; j++)
                {
                    if (ContextEstimates.IsImagePart(kept[j]))
                    {
                        imageIndex = j;
                        break;
                    }
                }

                if (imageIndex < 0)
                    break;

                if (kept.Count == 1 && flat.Count - dropped.Count - 1 < MinimumRecentItems)
                {
                    floor.Vetoed = true;
                    break;
                }

                removedRefs.Add(kept[imageIndex].Entry.ContentInfo.ContentRef);
                removedEstimate += ContextEstimates.EstimatePartCost(kept[imageIndex]);
                kept.RemoveAt(imageIndex);
                removedParts++;
            }

            if (removedParts == 0)
                continue;

            imageCount -= removedParts;
            imagesRemoved += removedParts;
            remainingImages[i] -= removedParts;
            long share = ContextEstimates.ShareOfItemCost(remainingCost[i], removedEstimate, itemEstimate);
            tokensRemoved += share;
            remainingCost[i] -= share;

            if (kept.Count == 0)
            {
                dropped.Add(i);
            }
            else
            {
                rewritten[i] = item with { Content = kept };
                if (item.Seq is int itemSeq)
                    partRemovals.Add(new SupersedePartRemoval(itemSeq, removedRefs));
            }
        }

        return new ImageTrimResult(dropped, partRemovals, tokensRemoved, imagesRemoved);
    }

    /// <summary>Rebuilds the runs from the surviving items.</summary>
    /// <remarks>Emptied runs are dropped and each surviving run's start seq is recomputed.</remarks>
    /// <param name="runs">The window's original runs.</param>
    /// <param name="flat">The flattened window.</param>
    /// <param name="dropped">The indices of the dropped items.</param>
    /// <param name="rewritten">The items rewritten by part removal, by flat index.</param>
    /// <returns>The surviving runs, in order.</returns>
    internal static List<LlmContextRun> BuildRunsFromSurvivors(
        IReadOnlyList<LlmContextRun> runs,
        IReadOnlyList<FlatItem> flat,
        HashSet<int> dropped,
        IReadOnlyDictionary<int, LlmContextItem> rewritten)
    {
        List<LlmContextItem>[] survivors = runs.Select(_ => new List<LlmContextItem>()).ToArray();
        for (int i = 0; i < flat.Count; i++)
        {
            if (dropped.Contains(i))
                continue;
            FlatItem entry = flat[i];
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

    /// <summary>Subtracts the trim's removals from the window's carried sizes.</summary>
    /// <remarks>
    /// Dropped item costs and stripped part shares come off the token count. Removed images come off the image
    /// count. The result never goes below zero. The estimate share is not preserved under
    /// a transform and is set to null.
    /// </remarks>
    /// <param name="window">The window the trim ran against.</param>
    /// <param name="runs">The rebuilt surviving runs.</param>
    /// <param name="tokensRemoved">The token cost the trim removed.</param>
    /// <param name="imagesRemoved">The image parts the trim removed.</param>
    /// <returns>The updated window.</returns>
    internal static LlmContext ApplyTrimToWindow(LlmContext window, IReadOnlyList<LlmContextRun> runs, long tokensRemoved, int imagesRemoved)
        => window with
        {
            Runs = runs,
            TokenCount = (int)Math.Max(0L, window.TokenCount - tokensRemoved),
            ImageCount = Math.Max(0, window.ImageCount - imagesRemoved),
            EstimatedTokenCount = null,
        };

    /// <summary>The outcome of the token trim.</summary>
    /// <param name="Dropped">The indices of the dropped items.</param>
    /// <param name="TokensRemoved">The token cost the dropped items carried.</param>
    internal sealed record TokenTrimResult(HashSet<int> Dropped, long TokensRemoved);

    /// <summary>The outcome of the image trim.</summary>
    /// <param name="Dropped">The indices of the dropped items.</param>
    /// <param name="PartRemovals">The part-level removals to carry into the directive.</param>
    /// <param name="TokensRemoved">The token cost removed. Whole dropped items plus stripped part shares.</param>
    /// <param name="ImagesRemoved">The image parts removed, including those in dropped items.</param>
    internal sealed record ImageTrimResult(
        HashSet<int> Dropped,
        IReadOnlyList<SupersedePartRemoval> PartRemovals,
        long TokensRemoved,
        int ImagesRemoved);

    /// <summary>One item in the flattened window.</summary>
    /// <param name="RunIndex">The index of the run in the window's run list.</param>
    /// <param name="Item">The item.</param>
    internal readonly record struct FlatItem(int RunIndex, LlmContextItem Item);

    /// <summary>One pass over the flattened window.</summary>
    /// <param name="BySeq">Seq to flat index. Items without a seq are absent.</param>
    /// <param name="Pairs">Seq to partner seq. Covers both halves of each tool-call pair.</param>
    internal sealed record ItemIndexes(Dictionary<int, int> BySeq, Dictionary<int, int> Pairs)
    {
        /// <summary>Builds both indexes from the flattened window.</summary>
        /// <param name="flat">The flattened window.</param>
        /// <returns>The indexes.</returns>
        internal static ItemIndexes Build(IReadOnlyList<FlatItem> flat)
        {
            Dictionary<int, int> bySeq = [];
            Dictionary<string, int> callSeqs = [];
            Dictionary<string, int> resultSeqs = [];

            for (int i = 0; i < flat.Count; i++)
            {
                if (flat[i].Item.Seq is not int seq)
                    continue;

                bySeq[seq] = i;

                string? callId = ReadToolCallId(flat[i].Item);
                if (callId is null)
                    continue;

                if (flat[i].Item.Type == LlmContextItemTypes.ToolCall)
                    callSeqs[callId] = seq;
                else if (flat[i].Item.Type == LlmContextItemTypes.ToolResult)
                    resultSeqs[callId] = seq;
            }

            Dictionary<int, int> pairs = [];
            foreach ((string callId, int callSeq) in callSeqs)
            {
                if (!resultSeqs.TryGetValue(callId, out int resultSeq))
                    continue;
                pairs[callSeq] = resultSeq;
                pairs[resultSeq] = callSeq;
            }

            return new ItemIndexes(bySeq, pairs);
        }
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

    /// <summary>Tracks whether the item floor vetoed at least one drop.</summary>
    internal sealed class FloorTracker
    {
        /// <summary>True once the floor vetoed a drop.</summary>
        public bool Vetoed { get; set; }
    }
}
