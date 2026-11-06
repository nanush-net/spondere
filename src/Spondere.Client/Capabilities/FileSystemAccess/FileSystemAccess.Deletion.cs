using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Client.Gate;
using static Spondere.Client.Capabilities.FileSystemAccessHelpers;

namespace Spondere.Client.Capabilities;

// Deletion: the root is checked with Delete, recursive deletes walk permitted children and count user-policy skips.
internal sealed partial class FileSystemAccess
{
    /// <inheritdoc/>
    public Task<FileSystemTransferResult> DeleteAsync(
        string path, bool recursive = false, CancellationToken cancellationToken = default)
    {
        GatePathCheckOutcome check = _envelope.Check(path, GatePathAction.Delete);
        if (check != GatePathCheckOutcome.Permitted)
            return Task.FromResult(MapCheckOutcomeToResult(
                check,
                $"Path '{path}' does not exist.",
                $"Path '{path}' was denied by the user's policy."));

        if (File.Exists(path))
        {
            File.Delete(path);
            return Task.FromResult(Transferred());
        }

        if (Directory.Exists(path))
        {
            if (!recursive && Directory.EnumerateFileSystemEntries(path).Any())
                return Task.FromResult(TransferFailed($"Directory '{path}' is not empty; pass recursive to delete it."));

            int skipped = 0;

            if (recursive)
                skipped = DeleteChildren(path);

            Directory.Delete(path, recursive: false);
            return Task.FromResult(Transferred(skipped: skipped));
        }

        return Task.FromResult(AbsentTransfer($"Path '{path}' does not exist."));
    }

    /// <summary>Deletes a directory's permitted descendants, skipping denied subtrees.</summary>
    /// <remarks>Hidden descendants collapse to absence and are skipped without a count; user-policy denials are counted.</remarks>
    /// <param name="directoryPath">The delete-permitted directory whose children to remove.</param>
    /// <returns>How many descendants the user's policy skipped.</returns>
    private int DeleteChildren(string directoryPath)
    {
        int skipped = 0;

        foreach (string childPath in Directory.EnumerateFileSystemEntries(directoryPath))
        {
            GatePathCheckOutcome check = _envelope.Check(childPath, GatePathAction.Delete);

            if (check == GatePathCheckOutcome.Hidden)
                continue;

            if (check == GatePathCheckOutcome.DeniedByUserPolicy)
            {
                skipped++;
                continue;
            }

            if (Directory.Exists(childPath))
            {
                skipped += DeleteChildren(childPath);
                Directory.Delete(childPath, recursive: false);
            }
            else
            {
                File.Delete(childPath);
            }
        }

        return skipped;
    }
}
