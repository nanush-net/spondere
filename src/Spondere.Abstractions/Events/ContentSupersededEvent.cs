namespace Spondere.Abstractions.Events;

/// <summary>One replacement within a supersede operation: a contiguous range replaced by one content reference.</summary>
/// <param name="Targets">The targeted seqs in compact range format, for example "1-20,35".</param>
/// <param name="ContentRef">The content reference of the replacement content. Null on a targeting directive entry that asks to be filled; never null on a written event.</param>
public sealed record SupersedeReplacement(string Targets, string? ContentRef);

/// <summary>One rejected supersede target, with the reason it was rejected.</summary>
/// <param name="Targets">The targets that failed validation, in compact range format.</param>
/// <param name="Reason">Why the target was rejected.</param>
public sealed record SupersedeError(string Targets, string Reason);

/// <summary>One part-level removal within a supersede operation: strip specific content parts from a surviving item.</summary>
/// <param name="Seq">The seq of the item whose parts are removed.</param>
/// <param name="ContentRefs">The content references of the parts to remove from the item at <paramref name="Seq"/>.</param>
public sealed record SupersedePartRemoval(int Seq, IReadOnlyList<string> ContentRefs);

/// <summary>The payload of the ContentSuperseded event.</summary>
/// <remarks>
/// One record carries every operation from one compaction run. The event replaces nothing on the tape;
/// the extractor applies the operations during its forward walk. Reported errors carry no operations and are not applied.
/// </remarks>
public sealed record ContentSupersededData
{
    /// <summary>The replacements to apply, each one contiguous range with its replacement content reference.</summary>
    public required IReadOnlyList<SupersedeReplacement> Replacements { get; init; }

    /// <summary>The seqs to remove, in compact range format. Explicit removal targets from the directive.</summary>
    public required IReadOnlyList<string> Removals { get; init; }

    /// <summary>The part-level removals to apply to surviving items. Each entry strips the listed content parts from the item at the entry's seq.</summary>
    public required IReadOnlyList<SupersedePartRemoval> PartRemovals { get; init; }

    /// <summary>The seqs to remove that belong to the run that wrote the event. Separate from <see cref="Removals"/> for traceability.</summary>
    public required IReadOnlyList<string> Cleanups { get; init; }

    /// <summary>The targets that failed validation. Reported, not applied.</summary>
    public required IReadOnlyList<SupersedeError> Errors { get; init; }
}
