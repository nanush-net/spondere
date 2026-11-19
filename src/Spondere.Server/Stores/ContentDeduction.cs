using Spondere.Abstractions.Events;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>Selects the content an archive may move with its entity.</summary>
/// <remarks>
/// Content is content-addressed and shared by construction, so a reference is movable only when no live stream
/// references it. This type owns the tape line format for that question: an archive and a restore both read
/// content refs out of tapes, and one reader keeps the field name in one place.
/// <para>
/// The scan errs toward leaving content in place. A reference that is still reachable from any live tape stays
/// where it is; an orphan left live is a cleanup concern, not a data-loss one.
/// </para>
/// </remarks>
internal static class ContentDeduction
{
    /// <summary>The serialized content ref field, as the shared JSON profile writes it.</summary>
    /// <remarks>The envelope carries the reference and the snake-case profile writes it under this name.</remarks>
    private const string ContentRefField = "\"content_ref\":\"";

    /// <summary>Reads every content ref one tape carries.</summary>
    /// <remarks>A missing tape holds no refs, so a stream whose tape never landed contributes nothing.</remarks>
    /// <param name="tapePath">Path of the tape to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The distinct content refs on the tape. Empty when it carries none or does not exist. Never null.</returns>
    internal static async Task<IReadOnlyList<string>> RefsInTapeAsync(
        string tapePath,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(tapePath))
            return [];

        string[] lines = await File.ReadAllLinesAsync(tapePath, cancellationToken);
        HashSet<string> refs = new(StringComparer.Ordinal);

        foreach (string line in lines)
        {
            foreach (string contentRef in ContentRefsOf(line))
                refs.Add(contentRef);
        }

        return [.. refs];
    }

    /// <summary>Selects the content refs no live stream references.</summary>
    /// <param name="tapesRoot">Directory holding the user's live stream tapes.</param>
    /// <param name="candidateRefs">Content refs the archived streams reference.</param>
    /// <param name="archivedStreamIds">Ids of the streams being archived.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>The refs only the archived streams reference. Empty when every ref is shared. Never null.</returns>
    internal static async Task<IReadOnlyList<string>> UnsharedRefsAsync(
        string tapesRoot,
        IReadOnlyList<string> candidateRefs,
        IReadOnlyList<string> archivedStreamIds,
        CancellationToken cancellationToken)
    {
        if (candidateRefs.Count == 0)
            return [];

        if (!Directory.Exists(tapesRoot))
            return candidateRefs;

        HashSet<string> archived = new(archivedStreamIds, StringComparer.Ordinal);
        HashSet<string> candidates = new(candidateRefs, StringComparer.Ordinal);
        HashSet<string> stillReferenced = new(StringComparer.Ordinal);

        foreach (string tapePath in Directory.EnumerateFiles(tapesRoot, "*.jsonl", SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();

            // The streams being archived go with the project, so their references do not keep content alive.
            if (archived.Contains(Path.GetFileNameWithoutExtension(tapePath)))
                continue;

            IReadOnlyList<string> refs = await RefsInTapeAsync(tapePath, cancellationToken);

            foreach (string contentRef in refs)
            {
                if (candidates.Contains(contentRef))
                    stillReferenced.Add(contentRef);
            }

            if (stillReferenced.Count == candidates.Count)
                return [];
        }

        return [.. candidates.Where(contentRef => !stillReferenced.Contains(contentRef))];
    }

    /// <summary>Reads the content refs one serialized event line carries.</summary>
    /// <param name="line">The serialized event line.</param>
    /// <returns>The content refs on the line. Empty when it carries none. Never null.</returns>
    private static IEnumerable<string> ContentRefsOf(string line)
    {
        int searchFrom = 0;

        while (searchFrom < line.Length)
        {
            int start = line.IndexOf(ContentRefField, searchFrom, StringComparison.Ordinal);

            if (start < 0)
                yield break;

            int valueStart = start + ContentRefField.Length;
            int end = line.IndexOf('"', valueStart);

            if (end < 0)
                yield break;

            yield return line[valueStart..end];
            searchFrom = end + 1;
        }
    }
}
