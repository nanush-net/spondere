using Spondere.Abstractions.Events;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.ContextWindow.Helpers;

/// <summary>Merges supersede directives into one.</summary>
/// <remarks>
/// One merge, shared by every directive-converging node. Removals union by seq and reformat compactly.
/// Part removals union by seq, then by content ref. Clean references union in first-appearance order.
/// Errors and replacements keep input order. An empty input yields an empty directive.
/// A removal range that does not parse fails loud. Producers format their own removals, so a malformed range is a defect.
/// </remarks>
internal static class DirectiveMerge
{
    /// <summary>Merges the directives into one, in the order given.</summary>
    /// <param name="directives">The directives to merge, in convergence order.</param>
    /// <returns>The merged directive. Never null.</returns>
    /// <exception cref="FormatException">A removal range on a directive does not parse.</exception>
    internal static SupersedeTargetingDirective Merge(IReadOnlyList<SupersedeTargetingDirective> directives)
    {
        List<SupersedeReplacement> replacements = [];
        List<SupersedeError> errors = [];
        SortedSet<int> removalSeqs = [];
        HashSet<string> cleanRefs = [];
        List<string> orderedCleanRefs = [];
        Dictionary<int, List<string>> partRefs = [];
        HashSet<(int Seq, string ContentRef)> seenPartRefs = [];

        foreach (SupersedeTargetingDirective directive in directives)
        {
            replacements.AddRange(directive.Replacements);
            errors.AddRange(directive.Errors);

            foreach (string removal in directive.Removals)
                foreach (int seq in SeqRange.Parse(removal))
                    removalSeqs.Add(seq);

            foreach (string cleanRef in directive.CleanRefs)
            {
                if (cleanRefs.Add(cleanRef))
                    orderedCleanRefs.Add(cleanRef);
            }

            foreach (SupersedePartRemoval partRemoval in directive.PartRemovals)
            {
                foreach (string contentRef in partRemoval.ContentRefs)
                {
                    if (!seenPartRefs.Add((partRemoval.Seq, contentRef)))
                        continue;
                    if (!partRefs.TryGetValue(partRemoval.Seq, out List<string>? existing))
                    {
                        existing = [];
                        partRefs[partRemoval.Seq] = existing;
                    }
                    existing.Add(contentRef);
                }
            }
        }

        List<SupersedePartRemoval> partRemovals =
            [.. partRefs
                .OrderBy(pair => pair.Key)
                .Select(pair => new SupersedePartRemoval(pair.Key, pair.Value))];

        return new SupersedeTargetingDirective
        {
            Replacements = replacements,
            Removals = removalSeqs.Count > 0 ? [SeqRange.Format(removalSeqs)] : [],
            PartRemovals = partRemovals,
            CleanRefs = orderedCleanRefs,
            Errors = errors
        };
    }
}
