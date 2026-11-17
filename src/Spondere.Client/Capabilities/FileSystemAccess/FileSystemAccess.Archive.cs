using System.IO.Compression;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Client.Gate;
using static Spondere.Client.Capabilities.FileSystemAccessHelpers;

namespace Spondere.Client.Capabilities;

// Archive packing: the touched paths are checked first, then the zip is built from permitted children only.
internal sealed partial class FileSystemAccess
{
    /// <inheritdoc/>
    public async Task<FileSystemTransferResult> ArchiveAsync(string path, string archivePath, CancellationToken cancellationToken = default)
    {
        FileSystemTransferResult? refusal = TransferCheck(_envelope, path, archivePath, GatePathAction.Archive);
        if (refusal is not null)
            return refusal;

        if (File.Exists(path))
            return await ArchiveFileAsync(path, archivePath, cancellationToken);

        if (Directory.Exists(path))
            return await ArchiveDirectoryAsync(path, archivePath, cancellationToken);

        return AbsentTransfer($"Source path '{path}' does not exist.");
    }

    /// <summary>Packs one file as a single archive entry.</summary>
    /// <remarks>The source file is copied into the archive and stays in place; nothing is moved or removed.</remarks>
    /// <param name="filePath">The archive-permitted file to pack.</param>
    /// <param name="archivePath">Destination path of the archive file.</param>
    /// <param name="cancellationToken">Cancels the packing.</param>
    /// <returns>The outcome. Never null.</returns>
    private async Task<FileSystemTransferResult> ArchiveFileAsync(string filePath, string archivePath, CancellationToken cancellationToken)
    {
        byte[] content = await File.ReadAllBytesAsync(filePath, cancellationToken);

        await using FileStream archive = new(archivePath, FileMode.Create, FileAccess.Write, FileShare.None);
        using ZipArchive zip = new(archive, ZipArchiveMode.Create);

        ZipArchiveEntry entry = zip.CreateEntry(Path.GetFileName(filePath));
        await using Stream entryStream = entry.Open();
        await entryStream.WriteAsync(content, cancellationToken);

        return Transferred();
    }

    /// <summary>Packs a directory recursively, its name as the root folder inside the archive.</summary>
    /// <remarks>The source tree is copied into the archive and stays in place; nothing is moved or removed.</remarks>
    /// <param name="directoryPath">The archive-permitted directory to pack.</param>
    /// <param name="archivePath">Destination path of the archive file.</param>
    /// <param name="cancellationToken">Cancels the packing.</param>
    /// <returns>The outcome. Never null.</returns>
    private async Task<FileSystemTransferResult> ArchiveDirectoryAsync(string directoryPath, string archivePath, CancellationToken cancellationToken)
    {
        await using FileStream archive = new(archivePath, FileMode.Create, FileAccess.Write, FileShare.None);
        using ZipArchive zip = new(archive, ZipArchiveMode.Create);

        int skipped = await PackDirectoryAsync(zip, directoryPath, Path.GetFileName(directoryPath), cancellationToken);

        return Transferred(skipped: skipped);
    }

    /// <summary>Walks one directory and adds its permitted children to the archive.</summary>
    /// <remarks>
    /// The caller has authorized touching <paramref name="directoryPath"/>. Each child is checked with the archive's
    /// source action, which is read, because packing only reads the source tree. A hidden child is skipped without a
    /// count and a user-policy denial is counted, so the archive holds exactly the paths the tool was permitted to
    /// see.
    /// </remarks>
    /// <param name="zip">The archive being built.</param>
    /// <param name="directoryPath">The directory to walk.</param>
    /// <param name="entryPrefix">The entry prefix the directory's children pack under.</param>
    /// <param name="cancellationToken">Cancels the packing.</param>
    /// <returns>How many children the user's policy skipped.</returns>
    private async Task<int> PackDirectoryAsync(ZipArchive zip, string directoryPath, string entryPrefix, CancellationToken cancellationToken)
    {
        List<string> childPaths = [.. Directory.EnumerateFileSystemEntries(directoryPath)];
        childPaths.Sort(StringComparer.OrdinalIgnoreCase);

        int skipped = 0;

        // Packing only reads its source tree; the archive destination was checked once by TransferCheck.
        (GatePathAction sourceAction, _) = Translate(GatePathAction.Archive);

        foreach (string childPath in childPaths)
        {
            GatePathCheckOutcome check = _envelope.Check(childPath, sourceAction);

            if (check == GatePathCheckOutcome.Hidden)
                continue;

            if (check == GatePathCheckOutcome.DeniedByUserPolicy)
            {
                skipped++;
                continue;
            }

            string childEntry = entryPrefix + "/" + Path.GetFileName(childPath);

            if (Directory.Exists(childPath))
            {
                zip.CreateEntry(childEntry + "/");
                skipped += await PackDirectoryAsync(zip, childPath, childEntry, cancellationToken);
            }
            else if (File.Exists(childPath))
            {
                byte[] content = await File.ReadAllBytesAsync(childPath, cancellationToken);
                ZipArchiveEntry entry = zip.CreateEntry(childEntry);
                await using Stream entryStream = entry.Open();
                await entryStream.WriteAsync(content, cancellationToken);
            }
        }

        return skipped;
    }
}
