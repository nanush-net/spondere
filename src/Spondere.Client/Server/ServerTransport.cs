using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;

namespace Spondere.Client.Server;

/// <summary>The one HTTP transport every remote adapter routes through.</summary>
/// <remarks>
/// Every remote seam adapter reaches the server through this transport. Each request carries the auth token this
/// client was issued, which is what names the user on the server side.
/// A call whose absence is an expected outcome has a try variant that returns null on a not-found response
/// instead of throwing.
/// <para>
/// Any 401 the server returns raises <see cref="SessionExpired"/>. Subscribers tear down the local session;
/// nothing here retries or re-authenticates.
/// </para>
/// </remarks>
internal sealed class ServerTransport
{
    private readonly HttpClient _httpClient;
    private readonly Func<string?> _tokenProvider;

    /// <summary>Raised when the server answers 401 to any request this transport makes.</summary>
    /// <remarks>Handlers run inline on the request path; they must be cheap and must not call back into the server.</remarks>
    internal event EventHandler? SessionExpired;

    internal ServerTransport(HttpClient httpClient, Func<string?> tokenProvider)
    {
        _httpClient = httpClient;
        _tokenProvider = tokenProvider;
    }

    /// <summary>Posts a JSON body and returns the response body.</summary>
    /// <param name="path">Request path.</param>
    /// <param name="jsonBody">JSON request body.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The response body. Never null.</returns>
    /// <exception cref="HttpRequestException">The response reports a failure status.</exception>
    internal async Task<string> PostAsync(string path, string jsonBody, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = JsonRequest(HttpMethod.Post, path, jsonBody);

        using HttpResponseMessage response = await SendAsync(request, cancellationToken);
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
        using HttpRequestMessage request = JsonRequest(HttpMethod.Post, path, jsonBody);

        using HttpResponseMessage response = await SendAsync(request, cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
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
        using HttpRequestMessage request = Request(HttpMethod.Get, path);

        using HttpResponseMessage response = await SendAsync(request, cancellationToken);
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
        using HttpRequestMessage request = Request(HttpMethod.Get, path);

        using HttpResponseMessage response = await SendAsync(request, cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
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
        using HttpRequestMessage request = JsonRequest(HttpMethod.Put, path, jsonBody);

        using HttpResponseMessage response = await SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    /// <summary>Deletes a path.</summary>
    /// <param name="path">Request path.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>True when the response reports success; false otherwise. A not-found response reports false.</returns>
    internal async Task<bool> DeleteAsync(string path, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Request(HttpMethod.Delete, path);

        using HttpResponseMessage response = await SendAsync(request, cancellationToken);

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
        using HttpRequestMessage request = Request(HttpMethod.Delete, path);

        using HttpResponseMessage response = await SendAsync(request, cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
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
        using HttpRequestMessage request = Request(HttpMethod.Post, path);
        using ByteArrayContent content = new(body.ToArray());
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        request.Content = content;

        using HttpResponseMessage response = await SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    /// <summary>Gets raw bytes.</summary>
    /// <param name="path">Request path.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The response bytes. Never null.</returns>
    /// <exception cref="HttpRequestException">The response reports a failure status.</exception>
    internal async Task<ReadOnlyMemory<byte>> GetBytesAsync(string path, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Request(HttpMethod.Get, path);

        using HttpResponseMessage response = await SendAsync(request, cancellationToken);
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
        using HttpRequestMessage request = Request(HttpMethod.Get, path);

        using HttpResponseMessage response = await SendAsync(request, cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();

        byte[] bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        return bytes;
    }

    /// <summary>Sends a request and returns the status code and body without throwing on a failure status.</summary>
    /// <remarks>
    /// For call sites where a failure status carries a meaning the caller must read, such as a uniform refusal
    /// whose body the caller reports verbatim. A 401 still raises <see cref="SessionExpired"/>.
    /// </remarks>
    /// <param name="method">The HTTP method.</param>
    /// <param name="path">Request path.</param>
    /// <param name="jsonBody">JSON request body, or null for no body.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The response status and body. Never null.</returns>
    internal async Task<ServerReply> SendForStatusAsync(
        HttpMethod method,
        string path,
        string? jsonBody,
        CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = jsonBody is null
            ? Request(method, path)
            : JsonRequest(method, path, jsonBody);

        using HttpResponseMessage response = await SendAsync(request, cancellationToken);

        string body = await response.Content.ReadAsStringAsync(cancellationToken);
        return new ServerReply(response.StatusCode, body);
    }

    private HttpRequestMessage Request(HttpMethod method, string path)
    {
        HttpRequestMessage request = new(method, path);
        Authorize(request);
        return request;
    }

    private HttpRequestMessage JsonRequest(HttpMethod method, string path, string jsonBody)
    {
        HttpRequestMessage request = Request(method, path);
        StringContent content = new(jsonBody);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Content = content;
        return request;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken);

        if (response.StatusCode == HttpStatusCode.Unauthorized)
            SessionExpired?.Invoke(this, EventArgs.Empty);

        return response;
    }

    /// <summary>Attaches this client's auth token to a request.</summary>
    /// <remarks>
    /// The token is read per request rather than captured, so a request made after signing in carries the token
    /// that login produced. Before sign-in there is none, and the request goes out unauthenticated - the server
    /// refuses it, which is the correct outcome for a call made with no session.
    /// </remarks>
    /// <param name="request">The request to authorize.</param>
    private void Authorize(HttpRequestMessage request)
    {
        string? token = _tokenProvider();

        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }
}
