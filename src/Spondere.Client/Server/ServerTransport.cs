using System.Net.Http;
using System.Net.Http.Headers;

namespace Spondere.Client.Server;

/// <summary>The one HTTP transport every remote adapter routes through.</summary>
/// <remarks>
/// Every remote seam adapter reaches the server through this transport. Each request carries the user header,
/// which scopes the request to that user on the server.
/// A call whose absence is an expected outcome has a try variant that returns null on a not-found response
/// instead of throwing.
/// </remarks>
internal sealed class ServerTransport
{
    private readonly HttpClient _httpClient;
    private readonly string _userId;

    internal ServerTransport(HttpClient httpClient, string userId = "default")
    {
        _httpClient = httpClient;
        _userId = userId;
    }

    /// <summary>Posts a JSON body and returns the response body.</summary>
    /// <param name="path">Request path.</param>
    /// <param name="jsonBody">JSON request body.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The response body. Never null.</returns>
    /// <exception cref="HttpRequestException">The response reports a failure status.</exception>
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

    /// <summary>Posts a JSON body and returns null on a not-found response.</summary>
    /// <remarks>A missing target is an expected outcome, not an error, for example renaming a stream that was deleted concurrently.</remarks>
    /// <param name="path">Request path.</param>
    /// <param name="jsonBody">JSON request body.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The response body, or null when the response reports not found.</returns>
    /// <exception cref="HttpRequestException">The response reports a failure status other than not found.</exception>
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

    /// <summary>Gets a path and returns the response body.</summary>
    /// <param name="path">Request path.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The response body. Never null.</returns>
    /// <exception cref="HttpRequestException">The response reports a failure status.</exception>
    internal async Task<string> GetAsync(string path, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, path);
        request.Headers.Add("User-Id", _userId);

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    /// <summary>Gets a path and returns null on a not-found response.</summary>
    /// <remarks>Absence is an expected outcome, not an error, for a read where not found is a normal result.</remarks>
    /// <param name="path">Request path.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The response body, or null when the response reports not found.</returns>
    /// <exception cref="HttpRequestException">The response reports a failure status other than not found.</exception>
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

    /// <summary>Puts a JSON body and returns the response body.</summary>
    /// <param name="path">Request path.</param>
    /// <param name="jsonBody">JSON request body.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The response body. Never null.</returns>
    /// <exception cref="HttpRequestException">The response reports a failure status.</exception>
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

    /// <summary>Deletes a path.</summary>
    /// <param name="path">Request path.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>True when the response reports success; false otherwise. A not-found response reports false.</returns>
    internal async Task<bool> DeleteAsync(string path, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Delete, path);
        request.Headers.Add("User-Id", _userId);

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);

        return response.IsSuccessStatusCode;
    }

    /// <summary>Deletes a path and returns the response body.</summary>
    /// <remarks>Used where the outcome is more than success or failure - a delete that reports whether it removed anything.</remarks>
    /// <param name="path">Request path.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The response body, or null when the response reports not found.</returns>
    /// <exception cref="HttpRequestException">The response reports a failure status other than not found.</exception>
    internal async Task<string?> TryDeleteAsync(string path, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Delete, path);
        request.Headers.Add("User-Id", _userId);

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);

        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    /// <summary>Posts raw bytes.</summary>
    /// <param name="path">Request path.</param>
    /// <param name="body">Bytes to send.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <exception cref="HttpRequestException">The response reports a failure status.</exception>
    internal async Task PostBytesAsync(string path, ReadOnlyMemory<byte> body, CancellationToken cancellationToken)
    {
        using ByteArrayContent content = new(body.ToArray());
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

        using HttpRequestMessage request = new(HttpMethod.Post, path) { Content = content };
        request.Headers.Add("User-Id", _userId);

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    /// <summary>Gets raw bytes.</summary>
    /// <param name="path">Request path.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The response bytes. Never null.</returns>
    /// <exception cref="HttpRequestException">The response reports a failure status.</exception>
    internal async Task<ReadOnlyMemory<byte>> GetBytesAsync(string path, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, path);
        request.Headers.Add("User-Id", _userId);

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        byte[] bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        return bytes;
    }

    /// <summary>Gets raw bytes and returns null on a not-found response.</summary>
    /// <remarks>Absence is an expected outcome, not an error.</remarks>
    /// <param name="path">Request path.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The response bytes, or null when the response reports not found.</returns>
    /// <exception cref="HttpRequestException">The response reports a failure status other than not found.</exception>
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
