namespace Spondere.Core.Content;

// Content-addressed store for event payloads.
// Key = SHA-256 hash of content bytes. Write-once, immutable, raw bytes.
// Separate seam from IStore<T> (entity-keyed, mutable, JSON-serialized).
public interface IContentStore
{
    ValueTask StoreAsync(string contentRef, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);

    // Absence convention: null when the ref is not present, instead of throwing.
    ValueTask<ReadOnlyMemory<byte>?> GetAsync(string contentRef, CancellationToken cancellationToken);
}