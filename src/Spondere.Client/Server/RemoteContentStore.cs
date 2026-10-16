using Spondere.Core.Content;

namespace Spondere.Client.Server;

/// <summary>A content store backed by the server over HTTP.</summary>
/// <remarks>Uses the shared transport's byte methods, which send the user header on every request.</remarks>
internal sealed class RemoteContentStore : IContentStore
{
    private readonly ServerTransport _transport;

    internal RemoteContentStore(ServerTransport transport)
    {
        _transport = transport;
    }

    /// <summary>Stores content under its reference.</summary>
    /// <param name="contentRef">Reference to store the content under.</param>
    /// <param name="content">Content bytes to store.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status.</exception>
    public async ValueTask StoreAsync(string contentRef, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        string path = $"/content/{contentRef}";
        await _transport.PostBytesAsync(path, content, cancellationToken);
    }

    /// <summary>Reads content by its reference.</summary>
    /// <param name="contentRef">Reference to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The stored bytes, or null when the reference is not present.</returns>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status other than not found.</exception>
    public async ValueTask<ReadOnlyMemory<byte>?> GetAsync(string contentRef, CancellationToken cancellationToken)
    {
        string path = $"/content/{contentRef}";
        return await _transport.TryGetBytesAsync(path, cancellationToken);
    }
}
