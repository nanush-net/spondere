namespace Spondere.Core.Persistence;

/// <summary>Moves a file to a destination path.</summary>
/// <remarks>
/// The move is a rename when both paths sit on the same volume, which is the normal case: the archive mirror lives
/// under the same data root as the live files. A destination on another volume cannot be renamed to, so that case
/// copies and then removes the source, which keeps the destination whole before the source goes away.
/// <para>
/// The volume is compared before the move rather than by catching the platform's refusal, because a failed rename
/// and a failed copy are not the same failure and a single catch would report neither honestly.
/// </para>
/// </remarks>
public static class FileMover
{
    /// <summary>Moves a file to a destination path, creating the destination directory.</summary>
    /// <param name="sourcePath">Path of the file to move. Must exist.</param>
    /// <param name="destinationPath">Path the file takes. An existing file is replaced.</param>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <exception cref="FileNotFoundException"><paramref name="sourcePath"/> names no file.</exception>
    /// <exception cref="IOException">The file could not be renamed or copied.</exception>
    /// <exception cref="UnauthorizedAccessException">The source or destination cannot be accessed.</exception>
    public static async Task MoveAsync(string sourcePath, string destinationPath, CancellationToken cancellationToken)
    {
        string? destinationDirectory = Path.GetDirectoryName(destinationPath);

        if (destinationDirectory is not null)
            Directory.CreateDirectory(destinationDirectory);

        if (SameVolume(sourcePath, destinationPath))
        {
            File.Move(sourcePath, destinationPath, overwrite: true);
            return;
        }

        // Copy first so the destination is complete before the source is removed: a failure mid-copy leaves the
        // source intact, and the archive never holds a half-written file.
        byte[] contents = await File.ReadAllBytesAsync(sourcePath, cancellationToken);
        await AtomicWrite.WriteAllBytesAsync(destinationPath, contents, cancellationToken);
        File.Delete(sourcePath);
    }

    /// <summary>Reports whether two paths sit on the same volume.</summary>
    /// <param name="sourcePath">One path. Must be absolute.</param>
    /// <param name="destinationPath">The other path. Must be absolute.</param>
    /// <returns>True when both paths resolve to the same volume root.</returns>
    private static bool SameVolume(string sourcePath, string destinationPath) =>
        string.Equals(
            Path.GetPathRoot(Path.GetFullPath(sourcePath)),
            Path.GetPathRoot(Path.GetFullPath(destinationPath)),
            StringComparison.OrdinalIgnoreCase);
}
