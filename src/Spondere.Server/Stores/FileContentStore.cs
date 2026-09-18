using Spondere.Core.Content;

namespace Spondere.Server.Stores;

// Content-addressed file store. Key = SHA-256 hash.
// Write-once, immutable, raw bytes. Dedup: skip if file exists.
internal sealed class FileContentStore : IContentStore
{
    private readonly string _root;
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    internal FileContentStore(string root)
    {
        _root = root;
        Directory.CreateDirectory(_root);
    }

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

    public async ValueTask<ReadOnlyMemory<byte>> GetAsync(string contentRef, CancellationToken cancellationToken)
    {
        string path = Path.Combine(_root, contentRef);

        if (!File.Exists(path))
            throw new FileNotFoundException($"Content '{contentRef}' not found.");

        byte[] bytes = await File.ReadAllBytesAsync(path, cancellationToken);
        return bytes;
    }
}