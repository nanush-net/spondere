namespace Spondere.Client.Services;

/// <summary>One directory listing: where it came from, how to go up, and what it holds.</summary>
/// <remarks>
/// The listing carries its own parent path because the client process is the one that knows the platform's
/// separator and the filesystem's root. A surface that worked the parent out itself would be a second owner of
/// path semantics, and would get it wrong on the first platform it did not anticipate.
/// </remarks>
public sealed record DirectoryListing
{
    /// <summary>The directory that was listed, as a canonical absolute path.</summary>
    public string Path { get; }

    /// <summary>The enclosing directory, or null when the listed directory is a filesystem root.</summary>
    public string? ParentPath { get; }

    /// <summary>The directory's entries, directories first, each group ordered by name.</summary>
    /// <value>Empty when the directory holds none. Never null.</value>
    public IReadOnlyList<FileSystemEntry> Entries { get; }

    /// <summary>Creates a directory listing.</summary>
    /// <param name="path">The directory that was listed, as a canonical absolute path.</param>
    /// <param name="parentPath">The enclosing directory, or null at a filesystem root.</param>
    /// <param name="entries">The directory's entries.</param>
    public DirectoryListing(string path, string? parentPath, IReadOnlyList<FileSystemEntry> entries)
    {
        Path = path;
        ParentPath = parentPath;
        Entries = entries;
    }
}
