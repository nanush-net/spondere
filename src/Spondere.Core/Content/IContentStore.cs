namespace Spondere.Core.Content;

/// <summary>A content-addressed store for event payloads.</summary>
/// <remarks>
/// The key is the SHA-256 hash of the content bytes. Content is written once, is immutable, and is stored
/// as raw bytes.
/// </remarks>
public interface IContentStore
{
    /// <summary>Stores content under its reference.</summary>
    /// <param name="contentRef">Reference to store the content under. Must equal the hash of <paramref name="content"/>.</param>
    /// <param name="content">Content bytes to store.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    ValueTask StoreAsync(string contentRef, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);

    /// <summary>Reads content by its reference.</summary>
    /// <remarks>Absence is data, not an error: a reference that is not present returns null instead of throwing.</remarks>
    /// <param name="contentRef">Reference to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The stored bytes, or null when the reference is not present.</returns>
    ValueTask<ReadOnlyMemory<byte>?> GetAsync(string contentRef, CancellationToken cancellationToken);
}
