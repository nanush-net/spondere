using Spondere.Core.Content;

namespace Spondere.Server.Stores;

/// <summary>A content-addressed store backed by files.</summary>
/// <remarks>
/// The key is the SHA-256 hash of the content bytes. Content is written once, is immutable, and is stored as
/// raw bytes. Storing content that is already present is skipped, which is the deduplication path.
/// </remarks>
internal sealed class FileContentStore : IContentStore
{
    private readonly string _root;
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    internal FileContentStore(string root)
    {
        _root = root;
        Directory.CreateDirectory(_root);
    }

    /// <summary>Stores content under its reference.</summary>
    /// <remarks>Content already present under the reference is left untouched. The bytes are flushed to disk before this returns.</remarks>
    /// <param name="contentRef">Reference to store the content under.</param>
    /// <param name="content">Content bytes to store.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public async ValueTask StoreAsync(string contentRef, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        string path = Path.Combine(_root, contentRef);

        if (File.Exists(path))
            return;

        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            if (File.Exists(path))
                return;

            await using FileStream file = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            await file.WriteAsync(content, cancellationToken);
            await file.FlushAsync(cancellationToken);
            file.Flush(flushToDisk: true);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Reads content by its reference.</summary>
    /// <param name="contentRef">Reference to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The stored bytes, or null when the reference is not present.</returns>
    public async ValueTask<ReadOnlyMemory<byte>?> GetAsync(string contentRef, CancellationToken cancellationToken)
    {
        string path = Path.Combine(_root, contentRef);

        if (!File.Exists(path))
            return null;

        byte[] bytes = await File.ReadAllBytesAsync(path, cancellationToken);
        return bytes;
    }
}
