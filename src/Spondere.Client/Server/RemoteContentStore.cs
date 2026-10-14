using Spondere.Core.Content;

namespace Spondere.Client.Server;

// IContentStore backed by the Spondere server over HTTP. Uses ServerTransport
// byte methods. User header sent by ServerTransport.
internal sealed class RemoteContentStore : IContentStore
{
    private readonly ServerTransport _transport;

    internal RemoteContentStore(ServerTransport transport)
    {
        _transport = transport;
    }

    public async ValueTask StoreAsync(string contentRef, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        string path = $"/content/{contentRef}";
        await _transport.PostBytesAsync(path, content, cancellationToken);
    }

    public async ValueTask<ReadOnlyMemory<byte>?> GetAsync(string contentRef, CancellationToken cancellationToken)
    {
        string path = $"/content/{contentRef}";
        return await _transport.TryGetBytesAsync(path, cancellationToken);
    }
}