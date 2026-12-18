using Spondere.Abstractions.Events;
using Spondere.Abstractions.Types;

namespace Spondere.Abstractions.Types.Resources;

/// <summary>The targeting directive for a supersede operation.</summary>
/// <remarks>
/// Flows between the strategy nodes and the supersede node. Targets are seqs as they appear on the tape.
/// A replacement entry must carry a content reference at the supersede node; a null reference fails validation.
/// </remarks>
public sealed record SupersedeTargetingDirective : IGraphType
{
    /// <summary>The replacements to apply, each one contiguous range with its replacement content reference, or null to request one be filled.</summary>
    public required IReadOnlyList<SupersedeReplacement> Replacements { get; init; }

    /// <summary>The seqs to remove, in compact range format. Explicit removal targets from the directive.</summary>
    public required IReadOnlyList<string> Removals { get; init; }

    /// <summary>The part-level removals to apply to surviving items. Each entry strips the listed content parts from the item at the entry's seq.</summary>
    public required IReadOnlyList<SupersedePartRemoval> PartRemovals { get; init; }

    /// <summary>The content references whose tape events the emit node resolves to seqs for removal.</summary>
    public required IReadOnlyList<string> CleanRefs { get; init; }

    /// <summary>The targets that failed validation. Reported, not applied.</summary>
    public required IReadOnlyList<SupersedeError> Errors { get; init; }

    /// <summary>The type metadata for the directive.</summary>
    public static GraphTypeDefinition GraphTypeDefinition =>
        new()
        {
            ClrType = typeof(SupersedeTargetingDirective),
            DisplayName = "Supersede Targeting Directive",
            SupportsPool = false,
            SupportsEmbedded = false
        };
}
