namespace Spondere.Client.FileSystem;

/// <summary>What a path turned out to be when the filesystem was asked.</summary>
public enum PathKind
{
    /// <summary>The path names a file.</summary>
    File,

    /// <summary>The path names a directory.</summary>
    Directory,

    /// <summary>The path could not be classified; <see cref="PathClassification.Reason"/> says why.</summary>
    Unknown,
}

/// <summary>How one path classified.</summary>
public sealed record PathClassification
{
    /// <summary>The path as it was given.</summary>
    public string Path { get; }

    /// <summary>What the path turned out to be.</summary>
    public PathKind Kind { get; }

    /// <summary>Why the path is unknown, or null when it is not.</summary>
    public string? Reason { get; }

    private PathClassification(string path, PathKind kind, string? reason)
    {
        Path = path;
        Kind = kind;
        Reason = reason;
    }

    /// <summary>Classifies the path as a file.</summary>
    /// <param name="path">The path as it was given.</param>
    /// <returns>The classification. Never null.</returns>
    public static PathClassification File(string path) => new(path, PathKind.File, null);

    /// <summary>Classifies the path as a directory.</summary>
    /// <param name="path">The path as it was given.</param>
    /// <returns>The classification. Never null.</returns>
    public static PathClassification Directory(string path) => new(path, PathKind.Directory, null);

    /// <summary>Reports that the path could not be classified.</summary>
    /// <param name="path">The path as it was given.</param>
    /// <param name="reason">Why the path could not be classified.</param>
    /// <returns>The classification. Never null.</returns>
    public static PathClassification Unknown(string path, string reason) => new(path, PathKind.Unknown, reason);
}
