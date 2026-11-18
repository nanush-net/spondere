using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Client.Gate;
using static Spondere.Client.Capabilities.FileSystemAccessHelpers;

namespace Spondere.Client.Capabilities;

// Multi-touch listing: the root and every entry are checked as reads, user-policy denials are counted.
internal sealed partial class FileSystemAccess
{
    /// <inheritdoc/>
    public Task<FSAccessResult<IReadOnlyList<FileSystemEntry>>> EnumerateFileSystemEntriesAsync(
        string path,
        string? searchPattern,
        EnumerationOptions options,
        CancellationToken cancellationToken = default)
    {
        GatePathCheckOutcome check = _envelope.Check(path, PathAccessLevel.Read);
        if (check != GatePathCheckOutcome.Permitted)
            return Task.FromResult(MapCheckOutcomeToResult<IReadOnlyList<FileSystemEntry>>(check));

        if (!Directory.Exists(path))
            return Task.FromResult(Absent<IReadOnlyList<FileSystemEntry>>());

        List<FileSystemEntry> entries = [];
        int skipped = 0;

        // Attention: with RecurseSubdirectories the OS walker decides which directories to enter, so a denied
        // directory is still descended into; the results stay clean because every yielded child gets its own Stat
        // check and only permitted ones surface. The design's "denied directories not descended into" is honored in
        // effect, not in the walk. Revisit when the path evaluator's envelope semantics land.
        foreach (string entryPath in Directory.EnumerateFileSystemEntries(path, searchPattern ?? "*", options))
        {
            GatePathCheckOutcome entryCheck = _envelope.Check(entryPath, PathAccessLevel.Read);

            if (entryCheck == GatePathCheckOutcome.Hidden)
                continue;

            if (entryCheck == GatePathCheckOutcome.DeniedByUserPolicy)
            {
                skipped++;
                continue;
            }

            FileSystemStatResult? stat = GetStat(entryPath);
            if (stat is null)
                continue;

            entries.Add(EntryFromStat(entryPath, stat));
        }

        return Task.FromResult(new FSAccessResult<IReadOnlyList<FileSystemEntry>>
        {
            Outcome = FSAccessOutcome.Succeeded,
            SkippedByPolicy = skipped,
            Value = entries,
            Message = string.Empty
        });
    }
}
