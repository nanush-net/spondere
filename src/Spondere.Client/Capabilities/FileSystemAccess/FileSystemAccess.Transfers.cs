using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Client.Gate;
using static Spondere.Client.Capabilities.FileSystemAccessHelpers;

namespace Spondere.Client.Capabilities;

// Transfers: both touched paths are checked before the move or copy; a recursive copy walks permitted children.
internal sealed partial class FileSystemAccess
{
    /// <inheritdoc/>
    public Task<FileSystemTransferResult> MoveAsync(string fromPath, string toPath, bool overwrite = false, CancellationToken cancellationToken = default)
    {
        FileSystemTransferResult? refusal = TransferCheck(_envelope, fromPath, PathAccessLevel.Write, toPath, PathAccessLevel.Write);
        if (refusal is not null)
            return Task.FromResult(refusal);

        if (!File.Exists(fromPath) && !Directory.Exists(fromPath))
            return Task.FromResult(AbsentTransfer($"Source path '{fromPath}' does not exist."));

        bool destinationExists = File.Exists(toPath) || Directory.Exists(toPath);
        if (destinationExists && !overwrite)
            return Task.FromResult(TransferFailed($"Target path '{toPath}' already exists; pass overwrite to replace it."));

        if (Directory.Exists(fromPath))
        {
            string? denied = FindDeniedDescendant(fromPath);
            if (denied is not null)
                return Task.FromResult(TransferFailed($"Path '{denied}' is denied by the user's policy; nothing was moved."));
        }

        if (destinationExists)
        {
            if (Directory.Exists(toPath))
            {
                string? deniedDestination = FindDeniedDescendant(toPath);
                if (deniedDestination is not null)
                    return Task.FromResult(TransferFailed($"Path '{deniedDestination}' is denied by the user's policy; the destination was not replaced."));
            }

            // Overwriting the destination retires it: to trash when the setting is on, permanently otherwise.
            if (_moveToTrash)
                MoveToTrash(toPath);
            else if (Directory.Exists(toPath))
                Directory.Delete(toPath, recursive: true);
            else
                File.Delete(toPath);
        }

        if (Directory.Exists(fromPath))
            Directory.Move(fromPath, toPath);
        else
            File.Move(fromPath, toPath);

        return Task.FromResult(Transferred());
    }

    /// <inheritdoc/>
    public Task<FileSystemTransferResult> CopyAsync(
        string fromPath, string toPath, bool recursive = false, CancellationToken cancellationToken = default)
    {
        FileSystemTransferResult? refusal = TransferCheck(_envelope, fromPath, PathAccessLevel.Read, toPath, PathAccessLevel.Write);
        if (refusal is not null)
            return Task.FromResult(refusal);

        if (Directory.Exists(fromPath))
        {
            if (!recursive)
                throw new ArgumentException(
                    $"Source path '{fromPath}' is a directory; pass recursive to copy it.", nameof(recursive));

            int skipped = CopyDirectory(fromPath, toPath);
            return Task.FromResult(Transferred(skipped: skipped));
        }

        if (!File.Exists(fromPath))
            return Task.FromResult(AbsentTransfer($"Source path '{fromPath}' does not exist."));

        File.Copy(fromPath, toPath, overwrite: true);
        return Task.FromResult(Transferred());
    }

    /// <summary>Copies a directory tree, denied entries skipped.</summary>
    /// <remarks>
    /// The copy checks each destination directory with Write as it creates it, so a denied destination level stops
    /// the copy of its subtree rather than writing through the envelope. Hidden entries collapse to absence and are
    /// skipped without a count; user-policy denials are counted.
    /// </remarks>
    /// <param name="sourcePath">The copy-permitted directory to copy.</param>
    /// <param name="destinationPath">The copy-permitted destination directory to create.</param>
    /// <returns>How many entries the user's policy skipped.</returns>
    private int CopyDirectory(string sourcePath, string destinationPath)
    {
        if (_envelope.Check(destinationPath, PathAccessLevel.Write) != GatePathCheckOutcome.Permitted)
            return 0;

        Directory.CreateDirectory(destinationPath);

        int skipped = 0;

        foreach (string childPath in Directory.EnumerateFileSystemEntries(sourcePath))
        {
            GatePathCheckOutcome check = _envelope.Check(childPath, PathAccessLevel.Read);

            if (check == GatePathCheckOutcome.Hidden)
                continue;

            if (check == GatePathCheckOutcome.DeniedByUserPolicy)
            {
                skipped++;
                continue;
            }

            string childDestination = Path.Combine(destinationPath, Path.GetFileName(childPath));

            if (Directory.Exists(childPath))
            {
                int destinationDenied = _envelope.Check(childDestination, PathAccessLevel.Write) != GatePathCheckOutcome.Permitted ? 1 : 0;

                skipped += destinationDenied;
                skipped += CopyDirectory(childPath, childDestination);
            }
            else
            {
                File.Copy(childPath, childDestination, overwrite: true);
            }
        }

        return skipped;
    }
}
