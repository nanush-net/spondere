using System.Text.Json;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Nodes;
using Spondere.Abstractions.Ports;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Trims the context window when a truncation trigger fires, and emits a durable directive for the drop.</summary>
/// <remarks>
/// Receives the trigger signals from the threshold detection node and the two targets from the configuration
/// node. When no trigger fires, the context passes through unchanged and no directive is emitted. When a trigger
/// fires, old items are dropped from the front (oldest first), image parts are stripped from surviving items,
/// the trimmed context is emitted for the current iteration, and a removals-only directive is emitted for the
/// supersede emit node so the drop is durable on the tape. When the drop set ends up empty (the floor vetoed
/// every drop, or no eligible item exists), no directive is emitted; the veto is recorded on the context
/// truncated event instead.
/// A drop never separates a tool call from its result: when the cut falls between them, the cut snaps forward to
/// take the partner too. The cut never crosses the anchor, the newest user input item — the anchor and everything
/// after it survive, and so do its image parts. Neither trim reduces the window below
/// <see cref="MinimumRecentItems"/> items; the floor counts items across the whole window, not per run.
/// The optional <see cref="Activation"/> input gates firing when wired: the node runs only when an activation
/// arrives and its other inputs are satisfied. When unwired, the node fires on its other inputs alone.
/// </remarks>
public sealed class TruncationTargetingNode : INode
{
    /// <summary>The minimum number of items every trim must leave in the window, counting tool calls and results.</summary>
    private const int MinimumRecentItems = 4;

    /// <summary>The input port carrying the activation that gates firing, when wired.</summary>
    public static readonly InputPort<ActivationSignal> Activation = new("activation",
        required: false,
        tooltip: "Optional gate. When wired, the node fires only when an activation arrives and its other inputs are satisfied; when unwired, it fires on its other inputs alone");

    /// <summary>The input port carrying the current context window.</summary>
    public static readonly InputPort<LlmContext> Context = new("context",
        tooltip: "The current context window, from the chat extractor. Contains only live items - items already removed by prior truncation or compaction events are absent");

    /// <summary>The input port carrying the token size to reduce to when token truncation fires.</summary>
    public static readonly InputPort<IntValue> TokenTarget = new("token_target",
        tooltip: "The context size, in tokens, to reduce to when token truncation fires");

    /// <summary>The input port carrying the image count to reduce to when image truncation fires.</summary>
    public static readonly InputPort<IntValue> ImageCountTarget = new("image_count_target",
        tooltip: "The image count to reduce to when image truncation fires");

    /// <summary>The input port carrying the token limit signal.</summary>
    public static readonly InputPort<BoolFlag> TokenLimitReached = new("token_limit_reached",
        tooltip: "Signal from the threshold node. When true, token truncation runs (both trims when truncate_together is on)");

    /// <summary>The input port carrying the image limit signal.</summary>
    public static readonly InputPort<BoolFlag> ImageLimitReached = new("image_limit_reached",
        tooltip: "Signal from the threshold node. When true, image truncation runs (both trims when truncate_together is on)");

    /// <summary>The output port carrying the trimmed (or unchanged) context window.</summary>
    public static readonly OutputPort<LlmContext> ContextOut = new("context",
        tooltip: "The context window after trimming, outputs the input context unchanged when no limit has reached");

    /// <summary>The output port carrying the directive that records the drop.</summary>
    public static readonly OutputPort<SupersedeTargetingDirective> Directive = new("directive",
        tooltip: "A removals-only directive recording what was dropped. Emitted only when a bool flag (token_limit_reached or image_limit_reached) was set and at least one drop was made; omitted otherwise. Wire it to a SupersedeEmitNode");

    /// <summary>Whether one trigger fires both trims in the same pass.</summary>
    public static readonly ValueField<BoolFlag> TruncateTogether = new("truncate_together",
        new BoolFlag { Value = false });

    /// <summary>The node's descriptor.</summary>
    /// <value>Declares six input ports, two output ports, one value field, and the truncated event on its surface. Never null.</value>
    public NodeDescriptor Descriptor { get; } = new(
        NodeVersion: 1,
        Category: "Context Management",
        Description: "Trims the context window when a threshold is crossed. Drops old conversation items to fit a token budget, and/or strips old images to fit an image-count limit. The trimmed context goes to your request builder for the current turn. The directive goes to a SupersedeEmitNode so the drop persists on the tape - future turns see the trimmed window automatically, with no re-trimming.",
        InputPorts: [Activation.ToDescriptor(), Context.ToDescriptor(), TokenTarget.ToDescriptor(), ImageCountTarget.ToDescriptor(), TokenLimitReached.ToDescriptor(), ImageLimitReached.ToDescriptor()],
        OutputPorts: [ContextOut.ToDescriptor(), Directive.ToDescriptor()],
        ValueFields: [TruncateTogether.ToDescriptor()],
        EmittedEvents: [SemanticEventTypes.Describe(SemanticEventTypes.ContextTruncated)]);

    /// <summary>The node author's default values for free-form inputs.</summary>
    /// <value>Always null. The coupling flag is a value field.</value>
    public NodeDefaults? Defaults => null;

    /// <summary>Trims the window when a trigger fires and reports what was dropped.</summary>
    /// <remarks>
    /// When no trigger is active, the context passes through unchanged, no directive is emitted, and no event is
    /// written. When a trigger is active, the token trim runs first when enabled, then the image trim on what
    /// survives. The directive fires only when at least one drop was made; the emit node downstream turns it into a
    /// <see cref="SemanticEventTypes.ContentSuperseded"/> event. An empty drop set emits no directive.
    /// </remarks>
    /// <param name="context">The node's execution context. Carries the context window, the targets, the trigger signals, and the coupling flag.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>A completed result carrying the trimmed context, and the directive when at least one drop was made, or a failed result when an input is missing.</returns>
    public async Task<NodeResult> ExecuteAsync(INodeContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        InputReader inputReader = this.ReadInputs(context)
            .GetFirst(Context, out LlmContext window)
            .GetFirst(TokenTarget, out IntValue tokenTarget)
            .GetFirst(ImageCountTarget, out IntValue imageCountTarget)
            .GetFirst(TokenLimitReached, out BoolFlag tokenLimitReached)
            .GetFirst(ImageLimitReached, out BoolFlag imageLimitReached);

        if (inputReader.Fail is { } fail)
            return fail;

        bool truncateTogether = ((BoolFlag)context.ValueFields[TruncateTogether.Name]).Value;

        bool runToken = tokenLimitReached.Value || (truncateTogether && imageLimitReached.Value);
        bool runImage = imageLimitReached.Value || (truncateTogether && tokenLimitReached.Value);

        if (!runToken && !runImage)
            return NodeResult.SetOutputPort(ContextOut, window).Complete();

        TruncationOutcome outcome = ApplyTrim(window, runToken, runImage, tokenTarget.Value, imageCountTarget.Value);

        await EmitContextTruncatedAsync(context, outcome, cancellationToken);

        OutputBuilder result = NodeResult.SetOutputPort(ContextOut, new LlmContext { Runs = outcome.Runs });
        if (outcome.HasChanges)
            result.Set(Directive, BuildDirective(outcome));
        return result.Complete();
    }

    /// <summary>Flattens the window, applies the active trims, and rebuilds the runs.</summary>
    /// <remarks>
    /// The token trim drops items from the front until the estimated total is at or below <paramref name="tokenTarget"/>,
    /// never splitting a tool call from its result and never crossing the anchor (the newest user input item).
    /// The image trim strips image parts from surviving items and drops tool pairs whose result carries an image,
    /// until at most <paramref name="imageCountTarget"/> images remain. Neither trim drops below
    /// <see cref="MinimumRecentItems"/> surviving items. Returns the rebuilt runs, the dropped seqs, the part-level
    /// removals, the estimated token totals before and after, and whether the floor vetoed a drop.
    /// </remarks>
    /// <param name="window">The context window to trim.</param>
    /// <param name="runToken">Whether the token trim runs.</param>
    /// <param name="runImage">Whether the image trim runs.</param>
    /// <param name="tokenTarget">The token size to reduce to.</param>
    /// <param name="imageCountTarget">The image count to reduce to.</param>
    /// <returns>The outcome of the trim pass.</returns>
    private static TruncationOutcome ApplyTrim(LlmContext window, bool runToken, bool runImage, int tokenTarget, int imageCountTarget)
    {
        List<ItemRef> flat = Flatten(window);
        int? anchor = AnchorIndex(flat);

        long[] costs = new long[flat.Count];
        long tokensBefore = 0;
        for (int i = 0; i < flat.Count; i++)
        {
            costs[i] = ContextEstimates.EstimateItemCost(flat[i].Item);
            tokensBefore += costs[i];
        }

        TruncationTrigger trigger = (runToken, runImage) switch
        {
            (true, true) => TruncationTrigger.TokenAndImage,
            (true, false) => TruncationTrigger.Token,
            (false, true) => TruncationTrigger.Image,
            _ => TruncationTrigger.None,
        };

        ItemIndexes indexes = ItemIndexes.Build(flat);

        FloorTracker floor = new();
        HashSet<int> dropped = runToken
            ? TrimTokens(flat, costs, tokenTarget, anchor, indexes, floor)
            : [];

        Dictionary<int, LlmContextItem> rewritten = [];
        IReadOnlyList<SupersedePartRemoval> partRemovals = runImage
            ? TrimImages(flat, dropped, rewritten, imageCountTarget, anchor, indexes, floor)
            : [];

        int imagesBefore = flat.Sum(entry => CountImages(entry.Item));

        long tokensAfter = 0;
        int imagesAfter = 0;
        for (int i = 0; i < flat.Count; i++)
        {
            if (dropped.Contains(i))
                continue;
            LlmContextItem item = rewritten.TryGetValue(i, out LlmContextItem? replacement) ? replacement : flat[i].Item;
            tokensAfter += ContextEstimates.EstimateItemCost(item);
            imagesAfter += CountImages(item);
        }

        List<LlmContextRun> runs = RebuildRuns(window.Runs, flat, dropped, rewritten);
        IReadOnlyList<int> droppedSeqs = [.. dropped
            .Select(index => flat[index].Item.Seq)
            .OfType<int>()
            .OrderBy(seq => seq)];

        return new TruncationOutcome(
            runs,
            trigger,
            dropped.Count,
            imagesBefore - imagesAfter,
            tokensBefore,
            tokensAfter,
            floor.Vetoed,
            droppedSeqs,
            partRemovals);
    }

    /// <summary>Flattens the runs into one window-ordered list of item references, tagged with the run they came from.</summary>
    private static List<ItemRef> Flatten(LlmContext context)
    {
        List<ItemRef> flat = [];
        for (int runIndex = 0; runIndex < context.Runs.Count; runIndex++)
            foreach (LlmContextItem item in context.Runs[runIndex].Items)
                flat.Add(new ItemRef(runIndex, item));
        return flat;
    }

    /// <summary>Finds the anchor: the index of the newest user input item, or null when the window holds none.</summary>
    private static int? AnchorIndex(IReadOnlyList<ItemRef> flat)
    {
        int? anchor = null;
        for (int i = 0; i < flat.Count; i++)
            if (flat[i].Item.Type == LlmContextItemTypes.UserInput)
                anchor = i;
        return anchor;
    }

    /// <summary>Drops items from the front until the estimated total is at most <paramref name="tokenTarget"/>.</summary>
    /// <remarks>Prefix-shaped with two boundaries: a drop never separates a tool call from its result (the cut snaps forward to take the partner too), and the cut never crosses the anchor. The floor vetoes drops below <see cref="MinimumRecentItems"/> surviving items.</remarks>
    /// <param name="flat">The flattened window.</param>
    /// <param name="costs">The estimated cost of each flattened item, aligned by index.</param>
    /// <param name="tokenTarget">The token size to reduce to.</param>
    /// <param name="anchor">The anchor index, or null when the window holds no user input.</param>
    /// <param name="indexes">The seq and pair indexes over the flattened window.</param>
    /// <param name="floor">The floor tracker to record a veto on.</param>
    /// <returns>The indices of the dropped items.</returns>
    private static HashSet<int> TrimTokens(
        IReadOnlyList<ItemRef> flat,
        IReadOnlyList<long> costs,
        int tokenTarget,
        int? anchor,
        ItemIndexes indexes,
        FloorTracker floor)
    {
        Dictionary<int, int> indexBySeq = indexes.BySeq;
        Dictionary<int, int> pairIndex = indexes.Pairs;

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

    /// <summary>Strips image parts and drops image-bearing pairs until at most <paramref name="imageCountTarget"/> images remain.</summary>
    /// <remarks>An image part in a message is dropped on its own — the message survives as text, and the part removal is recorded for the directive. A tool result carrying an image drops together with its tool call, and the pair counts as its items toward the floor. The anchor item keeps its parts. The floor vetoes removing a surviving item's last part when that would drop the window below <see cref="MinimumRecentItems"/> items.</remarks>
    /// <param name="flat">The flattened window.</param>
    /// <param name="dropped">The indices already dropped by the token trim; mutated in place.</param>
    /// <param name="rewritten">The items rewritten by part removal, by flat index.</param>
    /// <param name="imageCountTarget">The image count to reduce to.</param>
    /// <param name="anchor">The anchor index, or null when the window holds no user input.</param>
    /// <param name="indexes">The seq and pair indexes over the flattened window.</param>
    /// <param name="floor">The floor tracker to record a veto on.</param>
    /// <returns>The part-removals recorded during this trim.</returns>
    private static IReadOnlyList<SupersedePartRemoval> TrimImages(
        IReadOnlyList<ItemRef> flat,
        HashSet<int> dropped,
        Dictionary<int, LlmContextItem> rewritten,
        int imageCountTarget,
        int? anchor,
        ItemIndexes indexes,
        FloorTracker floor)
    {
        Dictionary<int, int> pairIndex = indexes.Pairs;
        Dictionary<int, int> indexBySeq = indexes.BySeq;

        int imageCount = 0;
        for (int i = 0; i < flat.Count; i++)
            if (!dropped.Contains(i))
                imageCount += CountImages(flat[i].Item);

        int itemCount = flat.Count - dropped.Count;
        List<SupersedePartRemoval> partRemovals = [];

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
                itemCount -= 1;
                imageCount -= CountImages(item);

                if (partnerIndex >= 0)
                {
                    LlmContextItem partner = rewritten.TryGetValue(partnerIndex, out LlmContextItem? rewrittenPartner)
                        ? rewrittenPartner
                        : flat[partnerIndex].Item;
                    dropped.Add(partnerIndex);
                    itemCount -= 1;
                    imageCount -= CountImages(partner);
                }
                continue;
            }

            List<InferenceContentPart> kept = [.. item.Content];
            List<string> removedRefs = [];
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

                // Removing the item's last part empties the item; the floor vetoes that.
                if (kept.Count == 1 && itemCount - 1 < MinimumRecentItems)
                {
                    floor.Vetoed = true;
                    break;
                }

                removedRefs.Add(kept[imageIndex].Entry.ContentInfo.ContentRef);
                kept.RemoveAt(imageIndex);
                removedParts++;
            }

            if (removedParts == 0)
                continue;

            imageCount -= removedParts;
            if (kept.Count == 0)
            {
                dropped.Add(i);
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
                if (item.Seq is int itemSeq)
                    partRemovals.Add(new SupersedePartRemoval(itemSeq, removedRefs));
            }
        }

        return partRemovals;
    }

    /// <summary>Rebuilds the runs from the surviving items, dropping emptied runs and recomputing each run's start seq.</summary>
    private static List<LlmContextRun> RebuildRuns(
        IReadOnlyList<LlmContextRun> runs,
        IReadOnlyList<ItemRef> flat,
        HashSet<int> dropped,
        IReadOnlyDictionary<int, LlmContextItem> rewritten)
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

    /// <summary>Counts the image parts in an item.</summary>
    private static int CountImages(LlmContextItem item) => item.Content.Count(ContextEstimates.IsImagePart);

    /// <summary>One pass over the flattened window: seq-to-index, and the bidirectional tool-call pair mapping.</summary>
    /// <param name="BySeq">Seq to flat index; items without a seq are absent.</param>
    /// <param name="Pairs">Seq to partner seq for both halves of each tool-call pair.</param>
    private sealed record ItemIndexes(Dictionary<int, int> BySeq, Dictionary<int, int> Pairs)
    {
        /// <summary>Builds both indexes from the flattened window.</summary>
        public static ItemIndexes Build(IReadOnlyList<ItemRef> flat)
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

    /// <summary>Builds the removals-only directive for the drop, including the part-removals.</summary>
    /// <param name="outcome">The trim outcome.</param>
    /// <returns>The directive to hand to the supersede emit node.</returns>
    private static SupersedeTargetingDirective BuildDirective(TruncationOutcome outcome)
        => new()
        {
            Replacements = [],
            Removals = outcome.DroppedSeqs.Count > 0 ? [SeqRange.Format(outcome.DroppedSeqs)] : [],
            PartRemovals = outcome.PartRemovals,
            CleanRefs = [],
            Errors = []
        };

    /// <summary>Emits the <see cref="SemanticEventTypes.ContextTruncated"/> diagnostic event for the trim.</summary>
    /// <param name="context">The node's execution context, the source of the emitter.</param>
    /// <param name="outcome">The trim outcome to report.</param>
    /// <param name="cancellationToken">Cancels the emission.</param>
    private static async Task EmitContextTruncatedAsync(
        INodeContext context,
        TruncationOutcome outcome,
        CancellationToken cancellationToken)
    {
        Dictionary<string, object?> data = new()
        {
            [EventDataFields.TruncationTrigger] = TriggerName(outcome.Trigger),
            [EventDataFields.ItemsDropped] = outcome.ItemsDropped,
            [EventDataFields.ImagesDropped] = outcome.ImagesDropped,
            [EventDataFields.TokensBefore] = outcome.TokensBefore,
            [EventDataFields.TokensAfter] = outcome.TokensAfter,
            [EventDataFields.FloorReached] = outcome.FloorReached,
            [EventDataFields.Range] = SeqRange.Format(outcome.DroppedSeqs),
        };

        await context.EventEmitter.EmitAsync(SemanticEventTypes.ContextTruncated, data, null, cancellationToken);
    }

    /// <summary>The trigger field value for the tape: <c>token</c>, <c>image</c>, or <c>token+image</c>.</summary>
    private static string TriggerName(TruncationTrigger trigger) => trigger switch
    {
        TruncationTrigger.Token => "token",
        TruncationTrigger.Image => "image",
        TruncationTrigger.TokenAndImage => "token+image",
        _ => "none",
    };

    /// <summary>One item in the flattened window, tagged with its run and position.</summary>
    /// <param name="RunIndex">The index of the run in the flattened run list.</param>
    /// <param name="Item">The item.</param>
    private readonly record struct ItemRef(int RunIndex, LlmContextItem Item);

    /// <summary>Tracks whether the minimum-recent-items floor vetoed at least one drop.</summary>
    private sealed class FloorTracker
    {
        /// <summary>True once the floor vetoed a drop.</summary>
        public bool Vetoed { get; set; }
    }

    /// <summary>The outcome of a trim pass.</summary>
    /// <param name="Runs">The surviving runs, in order.</param>
    /// <param name="Trigger">Which trims ran.</param>
    /// <param name="ItemsDropped">The number of items removed from the window.</param>
    /// <param name="ImagesDropped">The number of image parts removed, including those in dropped items.</param>
    /// <param name="TokensBefore">The estimated token cost of the window before trimming.</param>
    /// <param name="TokensAfter">The estimated token cost of the window after trimming.</param>
    /// <param name="FloorReached">Whether the minimum-recent-items floor vetoed at least one drop.</param>
    /// <param name="DroppedSeqs">The seqs of the dropped items, ascending; seq-less items are absent.</param>
    /// <param name="PartRemovals">The part-level removals to carry into the directive.</param>
    private sealed record TruncationOutcome(
        IReadOnlyList<LlmContextRun> Runs,
        TruncationTrigger Trigger,
        int ItemsDropped,
        int ImagesDropped,
        long TokensBefore,
        long TokensAfter,
        bool FloorReached,
        IReadOnlyList<int> DroppedSeqs,
        IReadOnlyList<SupersedePartRemoval> PartRemovals)
    {
        /// <summary>Whether the trim dropped anything: at least one item or at least one part removal.</summary>
        public bool HasChanges => DroppedSeqs.Count > 0 || PartRemovals.Count > 0;
    }

    /// <summary>Which trims ran.</summary>
    private enum TruncationTrigger
    {
        /// <summary>No trim ran.</summary>
        None,

        /// <summary>Only the token trim ran.</summary>
        Token,

        /// <summary>Only the image trim ran.</summary>
        Image,

        /// <summary>Both trims ran.</summary>
        TokenAndImage,
    }
}
