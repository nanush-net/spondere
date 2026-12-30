using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>Moves and copies the per-instance policy files that live next to the instance entity file.</summary>
/// <remarks>
/// An instance's tool policy and dispatch grants are stored as <c>{id}-tool-policy.json</c> and
/// <c>{id}-dispatch-policy.json</c> in the same directory as the instance entity file. Publishing, copying,
/// and archiving an instance move both files with the entity.
/// </remarks>
internal static class InstancePolicyFiles
{
    /// <summary>The suffixes of the per-instance policy files, appended to the instance id.</summary>
    internal static readonly string[] Suffixes = ["-tool-policy.json", "-dispatch-policy.json"];

    /// <summary>Builds the path of one policy file.</summary>
    /// <param name="dir">The directory that holds the instance's files.</param>
    /// <param name="id">The instance's id.</param>
    /// <param name="suffix">The policy file suffix, from <see cref="Suffixes"/>.</param>
    /// <returns>The full path. Never null or empty.</returns>
    internal static string PathFor(string dir, string id, string suffix) => Path.Combine(dir, id + suffix);

    /// <summary>Moves one policy file between directories, keeping the instance id.</summary>
    /// <param name="sourceDir">The directory that holds the file.</param>
    /// <param name="destDir">The directory the file moves to.</param>
    /// <param name="id">The instance's id.</param>
    /// <param name="suffix">The policy file suffix, from <see cref="Suffixes"/>.</param>
    /// <param name="cancellationToken">Cancels the move.</param>
    /// <exception cref="FileNotFoundException">The source file does not exist.</exception>
    /// <exception cref="IOException">The file could not be moved.</exception>
    /// <exception cref="UnauthorizedAccessException">The source or destination path cannot be accessed.</exception>
    internal static Task MoveOneAsync(string sourceDir, string destDir, string id, string suffix, CancellationToken cancellationToken)
        => FileMover.MoveAsync(PathFor(sourceDir, id, suffix), PathFor(destDir, id, suffix), cancellationToken);

    /// <summary>Moves every policy file that exists from one directory to another, keeping the instance id.</summary>
    /// <remarks>On failure, files already moved are moved back, so the set moves as one unit.</remarks>
    /// <param name="sourceDir">The directory that holds the files.</param>
    /// <param name="destDir">The directory the files move to.</param>
    /// <param name="id">The instance's id.</param>
    /// <param name="cancellationToken">Cancels the moves.</param>
    /// <returns>The suffixes that were moved. Never null.</returns>
    /// <exception cref="IOException">A file could not be moved. When rolling back the already-moved files also fails, the exception's message names the stranded files and the original failure is its inner exception.</exception>
    /// <exception cref="UnauthorizedAccessException">A file could not be moved.</exception>
    internal static async Task<IReadOnlyList<string>> MoveExistingAsync(string sourceDir, string destDir, string id, CancellationToken cancellationToken)
    {
        List<string> moved = [];
        try
        {
            foreach (string suffix in Suffixes)
            {
                if (!File.Exists(PathFor(sourceDir, id, suffix)))
                    continue;

                await MoveOneAsync(sourceDir, destDir, id, suffix, cancellationToken);
                moved.Add(suffix);
            }
        }
        catch (Exception original)
        {
            List<string> stranded = [];
            foreach (string suffix in moved)
            {
                try
                {
                    await MoveOneAsync(destDir, sourceDir, id, suffix, CancellationToken.None);
                }
                catch (Exception moveBack) when (moveBack is IOException or UnauthorizedAccessException)
                {
                    stranded.Add(PathFor(destDir, id, suffix));
                }
            }

            if (stranded.Count > 0)
                throw new IOException($"Could not roll back the policy move. Stranded files: {string.Join(", ", stranded)}", original);

            throw;
        }

        return moved;
    }

    /// <summary>Copies every policy file that exists under a new instance id.</summary>
    /// <remarks>Files copied before a failure are left in place; the caller deletes them.</remarks>
    /// <param name="sourceDir">The directory that holds the source files.</param>
    /// <param name="sourceId">The source instance's id.</param>
    /// <param name="destDir">The directory the copies land in.</param>
    /// <param name="destId">The id the copies carry.</param>
    /// <param name="cancellationToken">Cancels the copies.</param>
    /// <exception cref="IOException">A source file could not be read or a destination file could not be written.</exception>
    /// <exception cref="UnauthorizedAccessException">A file could not be accessed.</exception>
    internal static async Task CopyAsAsync(
        string sourceDir,
        string sourceId,
        string destDir,
        string destId,
        CancellationToken cancellationToken)
    {
        foreach (string suffix in Suffixes)
        {
            string source = PathFor(sourceDir, sourceId, suffix);
            if (!File.Exists(source))
                continue;

            string dest = PathFor(destDir, destId, suffix);
            byte[] contents = await File.ReadAllBytesAsync(source, cancellationToken);
            await AtomicWrite.WriteAllBytesAsync(dest, contents, cancellationToken);
        }
    }

    /// <summary>Deletes the policy files of one instance, ignoring files that do not exist.</summary>
    /// <remarks>Best effort: a file that cannot be deleted is reported, not thrown. Used to clean up after a failed copy.</remarks>
    /// <param name="dir">The directory that holds the files.</param>
    /// <param name="id">The instance's id.</param>
    /// <returns>The paths that could not be deleted. Empty when every delete succeeded.</returns>
    internal static IReadOnlyList<string> DeleteQuietly(string dir, string id)
    {
        List<string> failed = [];

        foreach (string suffix in Suffixes)
        {
            string path = PathFor(dir, id, suffix);
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failed.Add(path);
            }
        }

        return failed;
    }
}
