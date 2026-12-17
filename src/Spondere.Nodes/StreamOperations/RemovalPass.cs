using Spondere.Abstractions.Events;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Runs one removal strategy against the window and packages the outcome.</summary>
/// <remarks>
/// One implementation shared by the removal nodes. Reads the window's carried sizes, applies the trim,
/// rebuilds the surviving runs, subtracts the removed costs from the carried sizes, and reports what was removed.
/// A window within target, or a pass with the trim disabled, returns unchanged with no removal recorded.
/// </remarks>
internal static class RemovalPass
{
    /// <summary>The outcome of one removal pass.</summary>
    /// <param name="Window">The window to emit. The input window when nothing was removed.</param>
    /// <param name="Changed">Whether the pass removed anything.</param>
    /// <param name="TokensRemoved">The token cost the pass removed.</param>
    /// <param name="ImagesRemoved">The image parts the pass removed.</param>
    /// <param name="ItemsDropped">The number of items the pass dropped.</param>
    /// <param name="FloorVetoed">Whether the item floor vetoed at least one drop.</param>
    /// <param name="DroppedSeqs">The seqs of the dropped items, ascending.</param>
    /// <param name="PartRemovals">The part-level removals to carry into the directive.</param>
    /// <param name="MeasuredTokens">The window's measured token count before the pass, or null when unknown.</param>
    /// <param name="EstimatedShare">The share of the measured size attributable to estimates, or null when unknown.</param>
    internal sealed record Outcome(
        LlmContext Window,
        bool Changed,
        long TokensRemoved,
        int ImagesRemoved,
        int ItemsDropped,
        bool FloorVetoed,
        IReadOnlyList<int> DroppedSeqs,
        IReadOnlyList<SupersedePartRemoval> PartRemovals,
        long? MeasuredTokens,
        double? EstimatedShare);

    /// <summary>Trims the window against a token target.</summary>
    /// <param name="window">The window to trim.</param>
    /// <param name="tokenTarget">The token size to reduce to.</param>
    /// <param name="enabled">Whether the trim may run. When false, the window passes through unchanged.</param>
    /// <returns>The pass outcome.</returns>
    internal static Outcome RunTokenTrim(LlmContext window, int tokenTarget, bool enabled)
    {
        long? measured = window.TokenCount;
        long effective = window.TokenCount ?? ContextEstimates.EstimateContextCost(window);
        if (!enabled || effective <= tokenTarget)
            return Unchanged(window, measured);

        List<WindowTrim.FlatItem> flat = WindowTrim.FlattenWindow(window);
        long[] costs = [.. flat.Select(entry => WindowTrim.ReadItemTokenCost(entry.Item))];
        int? anchor = WindowTrim.FindAnchorIndex(flat);
        WindowTrim.ItemIndexes indexes = WindowTrim.ItemIndexes.Build(flat);
        WindowTrim.FloorTracker floor = new();

        WindowTrim.TokenTrimResult trim = WindowTrim.DropItemsToTokenTarget(flat, costs, tokenTarget, anchor, indexes, floor);

        int imagesRemoved = 0;
        foreach (int index in trim.Dropped)
            imagesRemoved += ContextEstimates.CountImages(flat[index].Item);

        return Complete(window, flat, trim.Dropped, [], [], trim.TokensRemoved, imagesRemoved, floor.Vetoed, measured);
    }

    /// <summary>Strips the window's images against an image-count target.</summary>
    /// <param name="window">The window to trim.</param>
    /// <param name="imageCountTarget">The image count to reduce to.</param>
    /// <param name="enabled">Whether the trim may run. When false, the window passes through unchanged.</param>
    /// <returns>The pass outcome.</returns>
    internal static Outcome RunImageTrim(LlmContext window, int imageCountTarget, bool enabled)
    {
        long? measured = window.TokenCount;
        int images = window.ImageCount ?? CountImages(window.Runs);
        if (!enabled || images <= imageCountTarget)
            return Unchanged(window, measured);

        List<WindowTrim.FlatItem> flat = WindowTrim.FlattenWindow(window);
        long[] costs = [.. flat.Select(entry => WindowTrim.ReadItemTokenCost(entry.Item))];
        int? anchor = WindowTrim.FindAnchorIndex(flat);
        WindowTrim.ItemIndexes indexes = WindowTrim.ItemIndexes.Build(flat);
        WindowTrim.FloorTracker floor = new();

        Dictionary<int, LlmContextItem> rewritten = [];
        WindowTrim.ImageTrimResult trim = WindowTrim.DropImagesToImageTarget(flat, rewritten, imageCountTarget, anchor, indexes, floor, costs);

        return Complete(window, flat, trim.Dropped, rewritten, trim.PartRemovals, trim.TokensRemoved, trim.ImagesRemoved, floor.Vetoed, measured);
    }

    /// <summary>Builds the removals-only directive for a trim outcome.</summary>
    /// <param name="outcome">The trim outcome.</param>
    /// <returns>The directive to merge with the incoming directives.</returns>
    internal static SupersedeTargetingDirective BuildRemovalsDirective(Outcome outcome) => new()
    {
        Replacements = [],
        Removals = outcome.DroppedSeqs.Count > 0 ? [SeqRange.Format(outcome.DroppedSeqs)] : [],
        PartRemovals = outcome.PartRemovals,
        CleanRefs = [],
        Errors = []
    };

    private static Outcome Unchanged(LlmContext window, long? measured)
        => new(window, false, 0, 0, 0, false, [], [], measured, ShareOf(window));

    private static Outcome Complete(
        LlmContext window,
        List<WindowTrim.FlatItem> flat,
        HashSet<int> dropped,
        Dictionary<int, LlmContextItem> rewritten,
        IReadOnlyList<SupersedePartRemoval> partRemovals,
        long tokensRemoved,
        int imagesRemoved,
        bool floorVetoed,
        long? measured)
    {
        bool changed = dropped.Count > 0 || partRemovals.Count > 0;
        if (!changed)
            return Unchanged(window, measured);

        List<int> droppedSeqs = [.. dropped
            .Select(index => flat[index].Item.Seq)
            .Where(seq => seq is not null)
            .Select(seq => seq!.Value)
            .OrderBy(seq => seq)];

        List<LlmContextRun> runs = WindowTrim.BuildRunsFromSurvivors(window.Runs, flat, dropped, rewritten);
        LlmContext trimmed = WindowTrim.ApplyTrimToWindow(window, runs, tokensRemoved, imagesRemoved);

        return new Outcome(trimmed, true, tokensRemoved, imagesRemoved, dropped.Count, floorVetoed, droppedSeqs, partRemovals, measured, ShareOf(window));
    }

    private static double? ShareOf(LlmContext window)
        => window is { TokenCount: > 0, EstimatedTokenCount: int estimated }
            ? (double)estimated / window.TokenCount.Value
            : null;

    private static int CountImages(IReadOnlyList<LlmContextRun> runs)
    {
        int count = 0;
        foreach (LlmContextRun run in runs)
            foreach (LlmContextItem item in run.Items)
                count += ContextEstimates.CountImages(item);
        return count;
    }
}
