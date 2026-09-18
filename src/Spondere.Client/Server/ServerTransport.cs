using System.Net.Http;
using System.Net.Http.Headers;

namespace Spondere.Client.Server;

// Shared HTTP transport to the Spondere server. All remote seam adapters
// (RemoteEventStore, RemoteContentStore) route through one transport.
// Tenant header (Tenant-Id) is sent on every request for multi-user scoping.
internal sealed class ServerTransport
{
    private readonly HttpClient _httpClient;
    private readonly string _tenantId;

    internal ServerTransport(HttpClient httpClient, string tenantId = "default")
    {
        _httpClient = httpClient;
        _tenantId = tenantId;
    }

    internal async Task<string> PostAsync(string path, string jsonBody, CancellationToken cancellationToken)
    {
        using StringContent content = new(jsonBody);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        using HttpRequestMessage request = new(HttpMethod.Post, path) { Content = content };
        request.Headers.Add("Tenant-Id", _tenantId);

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    internal async Task<string> GetAsync(string path, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, path);
        request.Headers.Add("Tenant-Id", _tenantId);

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    internal async Task PostBytesAsync(string path, ReadOnlyMemory<byte> body, CancellationToken cancellationToken)
    {
        using ByteArrayContent content = new(body.ToArray());
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

        using HttpRequestMessage request = new(HttpMethod.Post, path) { Content = content };
        request.Headers.Add("Tenant-Id", _tenantId);

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    internal async Task<ReadOnlyMemory<byte>> GetBytesAsync(string path, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, path);
        request.Headers.Add("Tenant-Id", _tenantId);

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        byte[] bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        return bytes;
    }
}