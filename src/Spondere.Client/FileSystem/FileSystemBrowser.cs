namespace Spondere.Client.FileSystem;

/// <summary>Lists directories on the machine this process runs on.</summary>
/// <remarks>
/// This is read-only. It returns names and structure and never file content. The paths it lists belong to the user's
/// own filesystem, reached at config time as user authority, so no policy is consulted here.
/// <para>
/// This is the data source for the in-browser picker, and the fallback whenever the operating system's own dialog
/// cannot open - see <see cref="IPathPicker"/>. It stays in service alongside the native picker rather than being
/// replaced by it.
/// </para>
/// </remarks>
public sealed class FileSystemBrowser
{
    /// <summary>Lists a directory's entries by name and kind, with the path to go up to.</summary>
    /// <remarks>
    /// This is synchronous because the platform offers no asynchronous directory enumeration, so there is nothing to
    /// await. Content is never read. The parent path is computed here rather than by the caller, because the
    /// platform's separator and root are this process's business.
    /// </remarks>
    /// <param name="path">Directory to list. Must be an absolute, canonical path.</param>
    /// <returns>The listing. Its entries are empty when the directory holds none. Never null.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty, is not an absolute path, or is not canonical.</exception>
    /// <exception cref="DirectoryNotFoundException"><paramref name="path"/> names no directory.</exception>
    public DirectoryListing ListDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new ArgumentException($"'{path}' is not an absolute path.", nameof(path));

        string canonicalPath = Path.GetFullPath(path);

        if (canonicalPath != path)
            throw new ArgumentException($"'{path}' is not a canonical path.", nameof(path));

        if (!Directory.Exists(canonicalPath))
            throw new DirectoryNotFoundException($"Directory '{canonicalPath}' was not found.");

        List<FileSystemEntry> directories = new();
        List<FileSystemEntry> files = new();

        foreach (string entryPath in Directory.EnumerateFileSystemEntries(canonicalPath))
        {
            string name = Path.GetFileName(entryPath);

            if (Directory.Exists(entryPath))
                directories.Add(new FileSystemEntry(name, isDirectory: true, entryPath));
            else
                files.Add(new FileSystemEntry(name, isDirectory: false, entryPath));
        }

        directories.Sort((left, right) => string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase));
        files.Sort((left, right) => string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase));

        return new DirectoryListing(canonicalPath, ParentOf(canonicalPath), [.. directories, .. files]);
    }

    /// <summary>Reads the enclosing directory of a path.</summary>
    /// <param name="canonicalPath">The path to go up from. Must be absolute and canonical.</param>
    /// <returns>The enclosing directory, or null when the path is a filesystem root.</returns>
    private static string? ParentOf(string canonicalPath) => Path.GetDirectoryName(canonicalPath) is { Length: > 0 } parent
        ? parent
        : null;
}
