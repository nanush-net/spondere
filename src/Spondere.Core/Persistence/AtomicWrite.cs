namespace Spondere.Core.Persistence;

/// <summary>Writes a file by writing a temporary file and moving it into place.</summary>
/// <remarks>A reader never observes a partially written file.</remarks>
public static class AtomicWrite
{
    /// <summary>Writes text to a path atomically.</summary>
    /// <param name="path">Path to write. An existing file is replaced.</param>
    /// <param name="contents">Text to write.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public static async Task WriteAllTextAsync(string path, string contents, CancellationToken cancellationToken)
    {
        string tempPath = $"{path}.{Guid.NewGuid():N}.tmp";

        await using (StreamWriter writer = new(tempPath))
        {
            await writer.WriteAsync(contents.AsMemory(), cancellationToken);
            await writer.FlushAsync(cancellationToken);
        }

        File.Move(tempPath, path, overwrite: true);
    }

    /// <summary>Writes bytes to a path atomically.</summary>
    /// <param name="path">Path to write. An existing file is replaced.</param>
    /// <param name="bytes">Bytes to write.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public static async Task WriteAllBytesAsync(string path, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        string tempPath = $"{path}.{Guid.NewGuid():N}.tmp";

        await using (FileStream stream = new(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            await stream.WriteAsync(bytes, cancellationToken);
            await stream.FlushAsync(cancellationToken);
        }

        File.Move(tempPath, path, overwrite: true);
    }
}
