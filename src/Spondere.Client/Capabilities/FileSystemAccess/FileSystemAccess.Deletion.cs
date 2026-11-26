using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Client.Gate;
using static Spondere.Client.Capabilities.FileSystemAccessHelpers;

namespace Spondere.Client.Capabilities;

// Deletion: the root is checked as a write; the whole tree is checked before anything is removed or moved.
// When trash is enabled, the checked path is moved into the trash directory instead of being deleted.
internal sealed partial class FileSystemAccess
{
    /// <inheritdoc/>
    public Task<FileSystemTransferResult> DeleteAsync(
        string path, bool recursive = false, CancellationToken cancellationToken = default)
    {
        GatePathCheckOutcome check = _envelope.Check(path, PathAccessLevel.Write);
        if (check != GatePathCheckOutcome.Permitted)
            return Task.FromResult(MapCheckOutcomeToResult(
                check,
                $"Path '{path}' does not exist.",
                $"Path '{path}' was denied by the user's policy."));

        if (File.Exists(path))
        {
            if (_moveToTrash)
                return Task.FromResult(MoveToTrash(path));

            File.Delete(path);
            return Task.FromResult(Transferred());
        }

        if (Directory.Exists(path))
        {
            if (!recursive && Directory.EnumerateFileSystemEntries(path).Any())
                return Task.FromResult(TransferFailed($"Directory '{path}' is not empty; pass recursive to delete it."));

            string? denied = FindDeniedDescendant(path);
            if (denied is not null)
            {
                string action = _moveToTrash ? "moved to trash" : "deleted";
                return Task.FromResult(TransferFailed($"Path '{denied}' is denied by the user's policy; nothing was {action}."));
            }

            if (_moveToTrash)
                return Task.FromResult(MoveToTrash(path));

            Directory.Delete(path, recursive: true);
            return Task.FromResult(Transferred());
        }

        return Task.FromResult(AbsentTransfer($"Path '{path}' does not exist."));
    }

    // The trash directory is a system location, not a user path: the move into it deliberately bypasses the
    // envelope, the same way a recycle bin sits outside the file-access policy. Confirmed by design.
    // The source path and its whole tree are checked before anything moves; if any descendant is denied,
    // the operation fails and nothing is moved.
    private FileSystemTransferResult MoveToTrash(string path)
    {
        Directory.CreateDirectory(_trashDir);

        string name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        string destination = UniqueTrashPath(name);

        if (File.Exists(path))
            File.Move(path, destination);
        else
            Directory.Move(path, destination);

        return Transferred();
    }

    private string UniqueTrashPath(string name)
    {
        string candidate = Path.Combine(_trashDir, name);
        int counter = 1;

        while (File.Exists(candidate) || Directory.Exists(candidate))
        {
            candidate = Path.Combine(_trashDir, $"{name}.{counter}");
            counter++;
        }

        return candidate;
    }

}
