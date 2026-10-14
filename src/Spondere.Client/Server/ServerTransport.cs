using System.Net.Http;
using System.Net.Http.Headers;

namespace Spondere.Client.Server;

// Shared HTTP transport to the Spondere server. All remote seam adapters
// (RemoteEventStreamStore, RemoteContentStore, RemoteStore<T>) route through one
// transport. User header (User-Id) is sent on every request for per-user
// scoping.
internal sealed class ServerTransport
{
    private readonly HttpClient _httpClient;
    private readonly string _userId;

    internal ServerTransport(HttpClient httpClient, string userId = "default")
    {
        _httpClient = httpClient;
        _userId = userId;
    }

    internal async Task<string> PostAsync(string path, string jsonBody, CancellationToken cancellationToken)
    {
        using StringContent content = new(jsonBody);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        using HttpRequestMessage request = new(HttpMethod.Post, path) { Content = content };
        request.Headers.Add("User-Id", _userId);

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    // POST that returns null on 404 instead of throwing. Used where a missing
    // target is an expected outcome, not an error (section 3: expected failures
    // are data) - e.g. renaming a stream that was concurrently deleted.
    internal async Task<string?> TryPostAsync(string path, string jsonBody, CancellationToken cancellationToken)
    {
        using StringContent content = new(jsonBody);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        using HttpRequestMessage request = new(HttpMethod.Post, path) { Content = content };
        request.Headers.Add("User-Id", _userId);

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);

        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    internal async Task<string> GetAsync(string path, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, path);
        request.Headers.Add("User-Id", _userId);

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    // GET that returns null on 404 instead of throwing. Used by
    // RemoteStore<T>.ReadAsync where Not Found is an expected outcome,
    // not an error (section 3: expected failures are data).
    internal async Task<string?> TryGetAsync(string path, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, path);
        request.Headers.Add("User-Id", _userId);

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);

        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    internal async Task<string> PutAsync(string path, string jsonBody, CancellationToken cancellationToken)
    {
        using StringContent content = new(jsonBody);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

        using HttpRequestMessage request = new(HttpMethod.Put, path) { Content = content };
        request.Headers.Add("User-Id", _userId);

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    internal async Task<bool> DeleteAsync(string path, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Delete, path);
        request.Headers.Add("User-Id", _userId);

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);

        return response.IsSuccessStatusCode;
    }

    internal async Task PostBytesAsync(string path, ReadOnlyMemory<byte> body, CancellationToken cancellationToken)
    {
        using ByteArrayContent content = new(body.ToArray());
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

        using HttpRequestMessage request = new(HttpMethod.Post, path) { Content = content };
        request.Headers.Add("User-Id", _userId);

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    internal async Task<ReadOnlyMemory<byte>> GetBytesAsync(string path, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, path);
        request.Headers.Add("User-Id", _userId);

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        byte[] bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        return bytes;
    }

    // GET bytes that returns null on 404 instead of throwing. Absence is an
    // expected outcome, not an error (section 3: expected failures are data).
    internal async Task<ReadOnlyMemory<byte>?> TryGetBytesAsync(string path, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, path);
        request.Headers.Add("User-Id", _userId);

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);

        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();

        byte[] bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        return bytes;
    }
}