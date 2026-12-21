using Spondere.Abstractions.Events;
using Spondere.Abstractions.Nodes;

namespace Spondere.Nodes.ContextWindow.Helpers;

/// <summary>Emits the ContextReduced event a strategy node writes when it shrinks the window.</summary>
/// <remarks>
/// The strategy nodes call this only when they removed something. A pass that changed nothing emits nothing.
/// The estimated share is omitted when the window cannot supply it.
/// </remarks>
internal static class ReductionDiagnostics
{
    /// <summary>The reduction method tag for the token-removal node.</summary>
    public const string MethodRemoveTokens = "remove_tokens";

    /// <summary>The reduction method tag for the image-removal node.</summary>
    public const string MethodRemoveImages = "remove_images";

    /// <summary>The reduction method tag for the compaction node.</summary>
    public const string MethodCompact = "compact_context";

    /// <summary>Emits the ContextReduced event for one node pass.</summary>
    /// <param name="context">The node's execution context. The source of the emitter.</param>
    /// <param name="method">The reduction method tag. One of the <c>Method*</c> constants.</param>
    /// <param name="target">The configured target the window was checked against.</param>
    /// <param name="measuredTokens">The window's measured token count before the reduction. Null when the window carries none.</param>
    /// <param name="estimatedShare">The fraction of the measured size attributable to estimates, in [0, 1]. Null when unavailable.</param>
    /// <param name="itemsDropped">The number of items removed.</param>
    /// <param name="imagesDropped">The number of image parts removed.</param>
    /// <param name="floorVetoed">Whether the item floor vetoed at least one drop.</param>
    /// <param name="droppedSeqs">The seqs of the dropped items.</param>
    /// <param name="cancellationToken">Cancels the emission.</param>
    public static async Task EmitAsync(
        INodeContext context,
        string method,
        long target,
        long? measuredTokens,
        double? estimatedShare,
        int itemsDropped,
        int imagesDropped,
        bool floorVetoed,
        IReadOnlyList<int> droppedSeqs,
        CancellationToken cancellationToken)
    {
        Dictionary<string, object?> data = new()
        {
            [EventDataFields.ReductionMethod] = method,
            [EventDataFields.Target] = target,
            [EventDataFields.ItemsDropped] = itemsDropped,
            [EventDataFields.ImagesDropped] = imagesDropped,
            [EventDataFields.FloorReached] = floorVetoed,
            [EventDataFields.Range] = SeqRange.Format(droppedSeqs)
        };

        if (measuredTokens is long measured)
            data[EventDataFields.MeasuredTokens] = measured;
        if (estimatedShare is double share)
            data[EventDataFields.EstimatedShare] = share;

        await context.EventEmitter.EmitAsync(SemanticEventTypes.ContextReduced, data, null, cancellationToken);
    }
}
