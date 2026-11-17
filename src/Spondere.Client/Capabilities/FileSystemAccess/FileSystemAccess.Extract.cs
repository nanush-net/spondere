using System.IO.Compression;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Client.Gate;
using static Spondere.Client.Capabilities.FileSystemAccessHelpers;

namespace Spondere.Client.Capabilities;

// Extract: the archive path is checked with the archive's source action, read, and every destination touch is a Write
// check; every entry is zip-slip guarded.
internal sealed partial class FileSystemAccess
{
    /// <inheritdoc/>
    public async Task<FileSystemTransferResult> ExtractAsync(
        string archivePath, string destinationPath, CancellationToken cancellationToken = default)
    {
        // Extraction reads the archive and writes its entries, so the dual action translates into those two single
        // actions.
        (GatePathAction sourceAction, _) = Translate(GatePathAction.Archive);

        GatePathCheckOutcome archiveCheck = _envelope.Check(archivePath, sourceAction);
        if (archiveCheck != GatePathCheckOutcome.Permitted)
            return MapCheckOutcomeToResult(
                archiveCheck,
                $"Source path '{archivePath}' does not exist.",
                $"Source path '{archivePath}' was denied by the user's policy.");

        if (!File.Exists(archivePath))
            return AbsentTransfer($"Source path '{archivePath}' does not exist.");

        if (!Directory.Exists(destinationPath))
        {
            FSAccessResult created = await CreateDirectoryAsync(destinationPath, cancellationToken);

            if (created.Outcome == FSAccessOutcome.DeniedByPolicy)
                return DeniedTransfer($"Destination path '{destinationPath}' was denied by the user's policy.");

            if (created.Outcome == FSAccessOutcome.Absent)
                return AbsentTransfer($"Destination path '{destinationPath}' does not exist.");
        }

        await using FileStream archive = new(
            archivePath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using ZipArchive zip = new(archive, ZipArchiveMode.Read);

        int skipped = 0;

        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            // An entry whose FullName ends with the separator is a directory marker the archive side wrote for an
            // empty directory; recreate the directory and move on. ZipArchive reports it with an empty Name.
            if (string.IsNullOrEmpty(entry.Name))
            {
                string? markerDestination = ResolveUnderDestination(entry.FullName, destinationPath);

                if (markerDestination is not null)
                    await CreateDirectoryAsync(markerDestination, cancellationToken);

                continue;
            }

            string? entryDestination = ResolveUnderDestination(entry.FullName, destinationPath);
            if (entryDestination is null)
                continue;

            string? parent = Path.GetDirectoryName(entryDestination);
            if (string.IsNullOrEmpty(parent))
                continue;

            if (_envelope.Check(parent, GatePathAction.Write) == GatePathCheckOutcome.Hidden)
                continue;

            GatePathCheckOutcome entryCheck = _envelope.Check(entryDestination, GatePathAction.Write);

            if (entryCheck == GatePathCheckOutcome.Hidden)
                continue;

            if (entryCheck == GatePathCheckOutcome.DeniedByUserPolicy)
            {
                skipped++;
                continue;
            }

            FSAccessResult parentsCreated = await CreateDirectoryAsync(parent, cancellationToken);

            if (parentsCreated.Outcome == FSAccessOutcome.DeniedByPolicy)
            {
                skipped++;
                continue;
            }

            if (parentsCreated.Outcome != FSAccessOutcome.Succeeded)
                continue;

            // Symlink gap: the FileStream follows a symlink planted at the destination path, so the write can land
            // outside the checked root. The path evaluator's canonicalization (path evaluator batch) closes this;
            // until then this is the one place a checked path can resolve elsewhere.
            await using Stream entryStream = entry.Open();
            await using FileStream output = new(entryDestination, FileMode.Create, FileAccess.Write, FileShare.None);
            await entryStream.CopyToAsync(output, cancellationToken);
        }

        return Transferred(skipped: skipped);
    }

    /// <summary>Resolves one archive entry name under the destination root.</summary>
    /// <remarks>
    /// Zip-slip guard: the entry name is canonicalized and must stay under the destination root. Returns null for an
    /// entry that escapes, which the caller skips.
    /// </remarks>
    /// <param name="entryName">The entry's name as stored in the archive.</param>
    /// <param name="destinationRoot">The canonical destination root.</param>
    /// <returns>The canonical destination path, or null when the entry escapes the root.</returns>
    private static string? ResolveUnderDestination(string entryName, string destinationRoot)
    {
        string combined = Path.GetFullPath(Path.Combine(destinationRoot, entryName));
        string root = Path.TrimEndingDirectorySeparator(destinationRoot);

        if (!combined.StartsWith(root, StringComparison.Ordinal))
            return null;

        return combined;
    }
}
