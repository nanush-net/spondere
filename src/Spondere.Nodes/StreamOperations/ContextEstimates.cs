using Spondere.Abstractions.Content;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Per-item cost estimates for context windows, shared by the extractor's walk, the measurement, and the threshold node.</summary>
/// <remarks>
/// The estimate is deliberately crude: text length divided by four, plus a fixed cost per image. It is stable
/// across iterations in a way that provider-reported token counts are not, which is what the trigger and the
/// target arithmetic need. A dropped item is a permanent change to the window, so the estimate only needs to
/// converge, not to be exact.
/// </remarks>
internal static class ContextEstimates
{
    /// <summary>The estimated token cost of one image part.</summary>
    public const int EstimatedImageTokens = 1500;

    /// <summary>Estimates one part's token cost: text length divided by four, plus the image estimate.</summary>
    /// <param name="part">The part to estimate.</param>
    /// <returns>The part's estimated token cost.</returns>
    public static long EstimatePartCost(InferenceContentPart part)
        => (part.Entry.Text?.Length ?? 0) / 4 + (IsImagePart(part) ? EstimatedImageTokens : 0);

    /// <summary>Estimates one item's token cost: text length divided by four, plus the image estimate.</summary>
    /// <param name="item">The item to estimate.</param>
    /// <returns>The estimated token cost of the item.</returns>
    public static long EstimateItemCost(LlmContextItem item)
    {
        long cost = 0;
        foreach (InferenceContentPart part in item.Content)
            cost += EstimatePartCost(part);
        return cost;
    }

    /// <summary>Estimates the token cost of a whole context window.</summary>
    /// <param name="context">The context window to estimate.</param>
    /// <returns>The estimated token cost of the window.</returns>
    public static long EstimateContextCost(LlmContext context)
    {
        long total = 0;
        foreach (LlmContextRun run in context.Runs)
            foreach (LlmContextItem item in run.Items)
                total += EstimateItemCost(item);
        return total;
    }

    /// <summary>Computes the share of a window's measured size attributable to estimates.</summary>
    /// <remarks>Null when the window carries no estimated share.</remarks>
    /// <param name="window">The window the share is computed for.</param>
    /// <returns>The share in [0, 1], or null when unknown.</returns>
    public static double? EstimatedShare(LlmContext window)
        => window is { TokenCount: > 0, EstimatedTokenCount: int estimated }
            ? (double)estimated / window.TokenCount
            : null;

    /// <summary>Counts the image parts in one item.</summary>
    /// <remarks>Binary tool results whose media type is an image count as images.</remarks>
    /// <param name="item">The item to count.</param>
    /// <returns>The number of image parts in the item.</returns>
    public static int CountImages(LlmContextItem item)
        => item.Content.Count(IsImagePart);

    /// <summary>Computes the share of an item's cost carried by a subset of its parts.</summary>
    /// <remarks>Parts weigh by their estimates. Returns zero when either estimate is zero.</remarks>
    /// <param name="itemCost">The item's cost to share out.</param>
    /// <param name="subsetEstimate">The summed estimate of the parts being priced.</param>
    /// <param name="itemEstimate">The summed estimate of all parts of the item.</param>
    /// <returns>The subset's share of the item cost, rounded to the nearest whole token.</returns>
    public static long ShareOfItemCost(long itemCost, long subsetEstimate, long itemEstimate)
    {
        if (itemEstimate <= 0 || subsetEstimate <= 0)
            return 0;

        return (long)Math.Round((double)subsetEstimate / itemEstimate * itemCost);
    }

    /// <summary>Counts the image parts in a context window, across all runs and items.</summary>
    /// <remarks>Binary tool results whose media type is an image count as images.</remarks>
    /// <param name="context">The context window to count.</param>
    /// <returns>The number of image parts in the window.</returns>
    public static int CountImages(LlmContext context)
        => CountImages(context.Runs);

    /// <summary>Counts the image parts across a sequence of runs.</summary>
    /// <remarks>Binary tool results whose media type is an image count as images.</remarks>
    /// <param name="runs">The runs to count.</param>
    /// <returns>The number of image parts across the runs.</returns>
    public static int CountImages(IReadOnlyList<LlmContextRun> runs)
    {
        int count = 0;
        foreach (LlmContextRun run in runs)
            foreach (LlmContextItem item in run.Items)
                foreach (InferenceContentPart part in item.Content)
                    if (IsImagePart(part))
                        count++;
        return count;
    }

    /// <summary>Reports whether a content part carries an image.</summary>
    /// <param name="part">The part to inspect.</param>
    /// <returns>True when the part's media type is an image.</returns>
    public static bool IsImagePart(InferenceContentPart part)
        => part.Entry.ContentInfo.MediaType == MediaType.Image;
}
