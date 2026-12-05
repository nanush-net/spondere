using Spondere.Abstractions.Events;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>Selects the content an archive may move with its entity.</summary>
/// <remarks>
/// A content ref is movable only when no live tape references it.
/// A ref still referenced by any live tape stays in place.
/// Live tapes are the *.jsonl files in the tapes root.
/// Tapes of the streams being archived are not live for this scan.
/// A filesystem error goes to the caller as the operating system error.
/// </remarks>
internal static class ContentDeduction
{
    /// <summary>The serialized content ref field, as the shared JSON profile writes it on a content array entry.</summary>
    private const string ContentRefField = "\"content_ref\":\"";

    /// <summary>Reads every content ref one tape carries.</summary>
    /// <remarks>A missing tape yields no refs.</remarks>
    /// <param name="tapePath">Path of the tape to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The distinct content refs on the tape. Empty when it carries none or does not exist. Never null.</returns>
    /// <exception cref="OperationCanceledException">The read is canceled.</exception>
    internal static async Task<IReadOnlyList<string>> GetRefsInTapeAsync(
        string tapePath,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(tapePath))
            return [];

        string[] lines = await File.ReadAllLinesAsync(tapePath, cancellationToken);
        HashSet<string> refs = new(StringComparer.Ordinal);

        foreach (string line in lines)
        {
            foreach (string contentRef in GetContentRefsOf(line))
                refs.Add(contentRef);
        }

        return [.. refs];
    }

    /// <summary>Selects the content refs no live stream references.</summary>
    /// <remarks>
    /// A missing tapes root yields every candidate ref.
    /// Tapes of the streams being archived are not scanned.
    /// The scan stops early when every candidate ref is still referenced.
    /// A missing tape yields no refs. A tape that fails to read fails the scan.
    /// </remarks>
    /// <param name="tapesRoot">Directory holding the live stream tapes.</param>
    /// <param name="candidateRefs">Content refs the archived streams reference.</param>
    /// <param name="archivedStreamIds">Ids of the streams being archived.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>The refs only the archived streams reference. Empty when every ref is shared. Never null.</returns>
    /// <exception cref="OperationCanceledException">The scan is canceled.</exception>
    internal static async Task<IReadOnlyList<string>> GetOrphanedRefsAsync(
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

            IReadOnlyList<string> refs = await GetRefsInTapeAsync(tapePath, cancellationToken);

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
    private static IEnumerable<string> GetContentRefsOf(string line)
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
