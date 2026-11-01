namespace Spondere.Client.FileSystem;

/// <summary>One entry in a directory listing.</summary>
/// <remarks>
/// This carries a name and a kind only. A listing never returns file content, because the picker selects locations
/// and reading content is the gate's business.
/// </remarks>
public sealed record FileSystemEntry
{
    /// <summary>The entry's name, without its directory.</summary>
    public string Name { get; }

    /// <summary>Whether the entry is a directory.</summary>
    public bool IsDirectory { get; }

    /// <summary>The entry's absolute path.</summary>
    public string FullPath { get; }

    /// <summary>Creates a directory listing entry.</summary>
    /// <param name="name">The entry's name, without its directory.</param>
    /// <param name="isDirectory">Whether the entry is a directory.</param>
    /// <param name="fullPath">The entry's absolute path.</param>
    public FileSystemEntry(string name, bool isDirectory, string fullPath)
    {
        Name = name;
        IsDirectory = isDirectory;
        FullPath = fullPath;
    }
}
