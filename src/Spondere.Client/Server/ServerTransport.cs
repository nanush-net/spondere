using System.Net.Http;
using System.Net.Http.Headers;

namespace Spondere.Client.Server;

// Shared HTTP transport to the Spondere server. All remote seam adapters
// (RemoteEventStore, future RemoteStore<T>) route through one transport.
// HttpClient is injected so IHttpClientFactory can wire it when a second
// HTTP consumer arrives (inference dispatcher).
internal sealed class ServerTransport
{
    private readonly HttpClient _httpClient;

    internal ServerTransport(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    internal async Task<string> PostAsync(string path, string jsonBody, CancellationToken cancellationToken)
    {
        using StringContent content = new(jsonBody);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        using HttpResponseMessage response = await _httpClient.PostAsync(path, content, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    internal async Task<string> GetAsync(string path, CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await _httpClient.GetAsync(path, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStringAsync(cancellationToken);
    }
}