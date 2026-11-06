using System.IO.Enumeration;

namespace Spondere.Abstractions.Capabilities.Interfaces;

/// <summary>The filesystem access point for tools and nodes. Every call is checked against the permission envelope before any IO happens.</summary>
public interface IFileSystemAccess : ICapability
{
    /// <summary>Reads a file's content, whole file or a byte range.</summary>
    /// <param name="path">Path of the file to read.</param>
    /// <param name="offset">First byte to read. Byte positions, not text positions.</param>
    /// <param name="length">Number of bytes to read; a negative length reads the whole file.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>
    /// The requested bytes. The read is short at the tail: min(length, size - offset) bytes come back.
    /// Absent when the file does not exist; denied by policy when the touch is denied.
    /// </returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    Task<FSAccessResult<ReadOnlyMemory<byte>>> ReadAsync(
        string path, long offset = -1, long length = -1, CancellationToken cancellationToken = default);

    /// <summary>Writes content to a file, creating or overwriting it.</summary>
    /// <param name="path">Path of the file to write. The destination directory must exist.</param>
    /// <param name="content">The content to write.</param>
    /// <param name="append">True appends, creating the file when missing; false creates or overwrites.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Succeeded, absent when a touched path does not exist, or denied by policy.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    Task<FSAccessResult> WriteAsync(
        string path, ReadOnlyMemory<byte> content, bool append = false, CancellationToken cancellationToken = default);

    /// <summary>Enumerates a directory's entries, flat or recursive, with pattern matching.</summary>
    /// <remarks>
    /// Entries denied by the user's policy are skipped and counted in the result; a denied directory is not
    /// descended into. Entries come in OS order; sorting is the caller's job.
    /// </remarks>
    /// <param name="path">Path of the directory to enumerate.</param>
    /// <param name="searchPattern">The match pattern, or null for every entry.</param>
    /// <param name="options">Recursion depth and matching options.</param>
    /// <param name="cancellationToken">Cancels the enumeration.</param>
    /// <returns>The entries, absent when the directory does not exist, or denied by policy.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    Task<FSAccessResult<IReadOnlyList<FileSystemEntry>>> EnumerateFileSystemEntriesAsync(
        string path,
        string? searchPattern,
        EnumerationOptions options,
        CancellationToken cancellationToken = default);

    /// <summary>Creates a directory and every missing level above it.</summary>
    /// <param name="path">Path of the directory to create.</param>
    /// <param name="cancellationToken">Cancels the creation.</param>
    /// <returns>Succeeded when the directory exists after the call; absent or denied by policy otherwise.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    Task<FSAccessResult> CreateDirectoryAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>Reads a path's metadata.</summary>
    /// <param name="path">Path to inspect.</param>
    /// <param name="cancellationToken">Cancels the inspection.</param>
    /// <returns>The metadata, absent when the path does not exist, or denied by policy.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    Task<FSAccessResult<FileSystemStatResult>> StatAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>Reports whether a path exists.</summary>
    /// <remarks>A denied touch returns the denial; the caller learns about the rule, never about the path.</remarks>
    /// <param name="path">Path to check.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>Whether the path exists; the value is meaningful only when the outcome is Succeeded.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    Task<FSAccessResult<bool>> ExistsAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>Deletes a file, or a directory flat or recursive.</summary>
    /// <remarks>Descendants denied by the user's policy are skipped and counted; the rest is deleted and the operation completes.</remarks>
    /// <param name="path">Path to delete.</param>
    /// <param name="recursive">True deletes the directory and its permitted descendants.</param>
    /// <param name="cancellationToken">Cancels the deletion.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    Task<FileSystemTransferResult> DeleteAsync(
        string path, bool recursive = false, CancellationToken cancellationToken = default);

    /// <summary>Moves a file or directory. Renaming is a move.</summary>
    /// <param name="fromPath">Path to move.</param>
    /// <param name="toPath">Destination path. An existing destination file is overwritten.</param>
    /// <param name="cancellationToken">Cancels the move.</param>
    /// <returns>The move's outcome.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    Task<FileSystemTransferResult> MoveAsync(
        string fromPath, string toPath, CancellationToken cancellationToken = default);

    /// <summary>Copies a file, or a directory flat or recursive.</summary>
    /// <remarks>Entries denied by the user's policy are skipped and counted; the permitted tree is copied.</remarks>
    /// <param name="fromPath">Path to copy.</param>
    /// <param name="toPath">Destination path. An existing destination file is overwritten.</param>
    /// <param name="recursive">True copies a directory tree.</param>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <returns>The copy's outcome.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    Task<FileSystemTransferResult> CopyAsync(
        string fromPath, string toPath, bool recursive = false, CancellationToken cancellationToken = default);

    /// <summary>Packs a file or directory into an archive file; the source stays in place.</summary>
    /// <param name="path">Path to pack.</param>
    /// <param name="archivePath">Destination path of the archive file. An existing destination file is overwritten.</param>
    /// <param name="cancellationToken">Cancels the packing.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    Task<FileSystemTransferResult> ArchiveAsync(
        string path, string archivePath, CancellationToken cancellationToken = default);

    /// <summary>Extracts an archive file under a destination directory.</summary>
    /// <remarks>
    /// Each entry name is canonicalized and must resolve under the destination root; an entry that escapes is skipped.
    /// Entries denied by the user's policy are skipped and counted. Missing destination parents are created.
    /// </remarks>
    /// <param name="archivePath">Path of the archive file.</param>
    /// <param name="destinationPath">Path of the directory the archive extracts under. Created when missing.</param>
    /// <param name="cancellationToken">Cancels the extraction.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    Task<FileSystemTransferResult> ExtractAsync(
        string archivePath, string destinationPath, CancellationToken cancellationToken = default);
}

/// <summary>One entry in an enumerated directory, with its stat.</summary>
public sealed record FileSystemEntry
{
    /// <summary>The entry's absolute path.</summary>
    public required string Path { get; init; }

    /// <summary>The entry's name.</summary>
    public required string Name { get; init; }

    /// <summary>Whether the entry is a file or a directory.</summary>
    public required FileSystemEntryKind Kind { get; init; }

    /// <summary>The file's size in bytes. Zero for a directory.</summary>
    public required long Size { get; init; }

    /// <summary>When the entry was created.</summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>When the entry was last modified.</summary>
    public required DateTimeOffset ModifiedAt { get; init; }

    /// <summary>The operating system's attributes.</summary>
    public required FileAttributes Attributes { get; init; }
}

/// <summary>Whether a listed entry is a file or a directory.</summary>
public enum FileSystemEntryKind
{
    /// <summary>A regular file.</summary>
    File,

    /// <summary>A directory.</summary>
    Directory,
}

/// <summary>A path's metadata.</summary>
public sealed record FileSystemStatResult
{
    /// <summary>Whether the path is a file or a directory.</summary>
    public required FileSystemEntryKind Kind { get; init; }

    /// <summary>The file's size in bytes. Zero for a directory.</summary>
    public required long Size { get; init; }

    /// <summary>When the path was created.</summary>
    public required DateTimeOffset CreatedAt { get; init; }

    /// <summary>When the path was last modified.</summary>
    public required DateTimeOffset ModifiedAt { get; init; }

    /// <summary>The operating system's attributes.</summary>
    public required FileAttributes Attributes { get; init; }
}

/// <summary>The outcome of an access request against the permission envelope.</summary>
public enum FSAccessOutcome
{
    /// <summary>The operation completed.</summary>
    Succeeded,

    /// <summary>A touched path does not exist.</summary>
    Absent,

    /// <summary>The user's policy denied the touch.</summary>
    DeniedByPolicy,
}

/// <summary>The result of an access request that carries no payload.</summary>
public sealed record FSAccessResult
{
    /// <summary>What the access request ended as.</summary>
    public required FSAccessOutcome Outcome { get; init; }

    /// <summary>How many paths the user's policy skipped. Hidden paths are never counted.</summary>
    /// <value>Zero unless the operation is a multi-touch member that skipped permitted-tree paths.</value>
    public required int SkippedByPolicy { get; init; }
}

/// <summary>The result of an access request that carries a payload.</summary>
/// <typeparam name="T">The payload's type.</typeparam>
public sealed record FSAccessResult<T>
{
    /// <summary>What the access request ended as.</summary>
    public required FSAccessOutcome Outcome { get; init; }

    /// <summary>How many paths the user's policy skipped. Hidden paths are never counted.</summary>
    /// <value>Zero unless the operation is a multi-touch member that skipped permitted-tree paths.</value>
    public required int SkippedByPolicy { get; init; }

    /// <summary>The operation's payload. Null unless the outcome is Succeeded.</summary>
    public required T? Value { get; init; }
}

/// <summary>The outcome of a move, copy, archive, extract, or delete.</summary>
public sealed record FileSystemTransferResult
{
    /// <summary>What the transfer ended as.</summary>
    public required FSAccessOutcome Outcome { get; init; }

    /// <summary>How many paths the user's policy skipped. Hidden paths are never counted.</summary>
    /// <value>Zero unless the transfer skipped permitted-tree paths.</value>
    public required int SkippedByPolicy { get; init; }

    /// <summary>What happened, worded so the LLM error message, the user, the log, and the event stream can all use it.</summary>
    /// <value>Never null. On failure, what failed and why. Empty when the transfer completed and there is nothing to report.</value>
    public required string Message { get; init; }
}
