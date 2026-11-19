using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Client.Server;

/// <summary>Dispatches inference to the Spondere server over HTTP.</summary>
/// <remarks>
/// Sends the request to the server, reads the newline-delimited JSON token stream, and routes each token to a
/// content stream channel by kind. A dropped connection reconnects from the cursor and continues.
/// The instance holds immutable configuration only, so it is safe as a singleton; every per-invocation value
/// lives inside the invocation.
/// </remarks>
internal sealed class RemoteInferenceDispatcher : IInferenceDispatcher
{
    private static readonly JsonSerializerOptions RequestJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    private static readonly JsonSerializerOptions WireJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    private readonly HttpClient _httpClient;
    private readonly string _serverUrl;
    private readonly Func<string?> _tokenProvider;

    /// <summary>The cursor position of one invocation.</summary>
    /// <remarks>Survives across the disconnect and reconnect boundary, so the client resumes from the right position. One instance per invocation, so it needs no synchronization.</remarks>
    private sealed class StreamState
    {
        /// <summary>Number of lines consumed so far.</summary>
        public int Cursor;
    }

    /// <summary>How a read of the response stream ended.</summary>
    private enum StreamReadOutcome
    {
        /// <summary>The result line was read.</summary>
        Result,

        /// <summary>The stream ended or the connection dropped.</summary>
        Disconnected
    }

    internal RemoteInferenceDispatcher(HttpClient httpClient, string serverUrl, Func<string?> tokenProvider)
    {
        _httpClient = httpClient;
        _serverUrl = serverUrl;
        _tokenProvider = tokenProvider;
    }

    /// <summary>Invokes inference and routes the streamed tokens to the content stream.</summary>
    /// <param name="request">The composed inference request.</param>
    /// <param name="contentStream">Stream to receive live tokens, or null when the caller wants no live content.</param>
    /// <param name="cancellationToken">Cancels the invocation.</param>
    /// <returns>The provider's result. Never null.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    /// <exception cref="InvalidOperationException">The server returned no request id, reported an error, or could not be reconnected.</exception>
    /// <exception cref="HttpRequestException">A request reports a failure status.</exception>
    public async Task<InferenceResult> InvokeAsync(LlmInferenceRequest request, IContentStream? contentStream, CancellationToken cancellationToken)
    {
        (string requestId, Stream responseStream) = await PostRequestAsync(request, cancellationToken);

        StreamState state = new();

        var (outcome, result) = await ReadStreamAsync(responseStream, contentStream, state, cancellationToken);

        if (outcome == StreamReadOutcome.Result)
            return result!;

        return await ReconnectAsync(requestId, contentStream, state, cancellationToken);
    }

    /// <summary>Posts the request and opens the response stream.</summary>
    /// <remarks>
    /// The response message is not disposed here, because the response stream stays open for the caller to
    /// read. The caller disposes the message through the reader wrapping the stream.
    /// </remarks>
    /// <param name="request">The inference request to send.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The request id for a later reconnect, and the response stream to read tokens from.</returns>
    /// <exception cref="InvalidOperationException">The server returned no request id header.</exception>
    /// <exception cref="HttpRequestException">The response reports a failure status.</exception>
    private async Task<(string requestId, Stream responseStream)> PostRequestAsync(
        LlmInferenceRequest request,
        CancellationToken cancellationToken)
    {
        string json = JsonSerializer.Serialize(request, RequestJsonOptions);

        using StringContent body = new(json, Encoding.UTF8, "application/json");
        using HttpRequestMessage httpRequest = new(HttpMethod.Post, $"{_serverUrl}/inference") { Content = body };
        Authorize(httpRequest);

        HttpResponseMessage response = await _httpClient.SendAsync(
            httpRequest,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        // The server explains a refusal in the body. Reading it before the status check is what lets that
        // explanation reach the user instead of a bare status code.
        if (!response.IsSuccessStatusCode)
            throw await RefuseAsync(response, cancellationToken);

        string? requestId = null;
        if (response.Headers.TryGetValues("Request-Id", out var ids))
            requestId = ids.FirstOrDefault();

        if (requestId is null)
            throw new InvalidOperationException("Server did not return Request-Id header.");

        Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return (requestId, stream);
    }

    /// <summary>Reads the response stream line by line, routing tokens to the content stream.</summary>
    /// <remarks>
    /// A stream end or a read failure reports a disconnect, which the caller reconnects from. A server error line
    /// or a malformed line throws: those are defects rather than disconnects, and they surface to the node that
    /// dispatched inference.
    /// </remarks>
    /// <param name="stream">The response stream to read.</param>
    /// <param name="contentStream">Stream to receive live tokens, or null.</param>
    /// <param name="state">The invocation's cursor state, advanced as lines are consumed.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Whether the result was read, and the result when it was.</returns>
    private static async Task<(StreamReadOutcome outcome, InferenceResult? result)> ReadStreamAsync(
        Stream stream,
        IContentStream? contentStream,
        StreamState state,
        CancellationToken cancellationToken)
    {
        using StreamReader reader = new(stream);

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string? line;

            try
            {
                line = await reader.ReadLineAsync(cancellationToken);
            }
            catch (IOException)
            {
                return (StreamReadOutcome.Disconnected, null);
            }

            if (line is null)
                return (StreamReadOutcome.Disconnected, null);

            state.Cursor++;

            InferenceResult? result = await TryParseLineAsync(line, contentStream);
            if (result is not null)
                return (StreamReadOutcome.Result, result);
        }
    }

    /// <summary>Reconnects after a dropped stream and continues reading.</summary>
    /// <remarks>Waits between attempts, and reads from the invocation's cursor, which advances as lines are consumed.</remarks>
    /// <param name="requestId">Id of the request to reconnect to.</param>
    /// <param name="contentStream">Stream to receive live tokens, or null.</param>
    /// <param name="state">The invocation's cursor state.</param>
    /// <param name="cancellationToken">Cancels the reconnection.</param>
    /// <returns>The provider's result. Never null.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    /// <exception cref="InvalidOperationException">The session was not found, or every attempt failed.</exception>
    private async Task<InferenceResult> ReconnectAsync(
        string requestId,
        IContentStream? contentStream,
        StreamState state,
        CancellationToken cancellationToken)
    {
        int[] delays = [500, 1000, 2000, 5000];

        for (int attempt = 0; attempt < delays.Length; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Delay(delays[attempt], cancellationToken);

            try
            {
                Stream stream = await OpenReconnectStreamAsync(requestId, state.Cursor, cancellationToken);
                var (outcome, result) = await ReadStreamAsync(stream, contentStream, state, cancellationToken);

                if (outcome == StreamReadOutcome.Result)
                    return result!;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                if (attempt == delays.Length - 1)
                    throw;
            }
        }

        throw new InvalidOperationException("Reconnect failed after all retries.");
    }

    /// <summary>Opens a reconnect stream from a cursor position.</summary>
    /// <param name="requestId">Id of the request to reconnect to.</param>
    /// <param name="from">Cursor position to resume from.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The response stream to read from.</returns>
    /// <exception cref="InvalidOperationException">The session is unknown or already completed.</exception>
    /// <exception cref="HttpRequestException">The response reports a failure status other than not found.</exception>
    private async Task<Stream> OpenReconnectStreamAsync(string requestId, int from, CancellationToken cancellationToken)
    {
        using HttpRequestMessage httpRequest = new(HttpMethod.Get, $"{_serverUrl}/inference/{requestId}/stream?from={from}");
        Authorize(httpRequest);

        HttpResponseMessage response = await _httpClient.SendAsync(
            httpRequest,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            throw new InvalidOperationException($"Inference session '{requestId}' not found or already completed.");

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStreamAsync(cancellationToken);
    }

    /// <summary>Builds the failure a refused inference request reports.</summary>
    /// <remarks>
    /// The server's own words are the useful part, so they are read from the body and used. A body that is absent
    /// or unreadable falls back to the status code, which is all there is to say at that point.
    /// </remarks>
    /// <param name="response">The refused response.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The failure to throw. Never null.</returns>
    private static async Task<HttpRequestException> RefuseAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        string detail;

        try
        {
            detail = await response.Content.ReadAsStringAsync(cancellationToken);
        }
        catch (HttpRequestException)
        {
            detail = "";
        }

        string reason = ReadErrorDetail(detail) ?? detail.Trim();

        if (reason.Length == 0)
            reason = "The server refused the request without saying why.";

        return new HttpRequestException(
            $"Inference refused by the server ({(int)response.StatusCode}): {reason}",
            inner: null,
            response.StatusCode);
    }

    /// <summary>Reads the message out of a server error body.</summary>
    /// <remarks>The server reports a refusal as <c>{"error": "..."}</c>; anything else is returned as written.</remarks>
    /// <param name="body">The response body.</param>
    /// <returns>The message, or null when the body is not a server error object.</returns>
    private static string? ReadErrorDetail(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return null;

        try
        {
            using JsonDocument document = JsonDocument.Parse(body);

            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("error", out JsonElement error)
                ? error.GetString()
                : null;
        }
        catch (JsonException)
        {
            // Not the server's error object. The caller falls back to the body as written.
            return null;
        }
    }

    /// <summary>Attaches this client's auth token to a request.</summary>
    /// <remarks>Read per request, so a reconnect after signing in carries the token that login produced.</remarks>
    /// <param name="request">The request to authorize.</param>
    private void Authorize(HttpRequestMessage request)
    {
        string? token = _tokenProvider();

        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    /// <summary>Parses one wire-format line.</summary>
    /// <remarks>A token line routes the token to its content stream channel. A result line returns the result. An error line throws.</remarks>
    /// <param name="line">The line to parse.</param>
    /// <param name="contentStream">Stream to receive a live token, or null.</param>
    /// <returns>The result when the line carries one; null otherwise.</returns>
    /// <exception cref="InvalidOperationException">The line reports a server error.</exception>
    private static async Task<InferenceResult?> TryParseLineAsync(string line, IContentStream? contentStream)
    {
        using JsonDocument doc = JsonDocument.Parse(line);
        JsonElement root = doc.RootElement;

        if (root.TryGetProperty("result", out JsonElement resultElement))
            return JsonSerializer.Deserialize<InferenceResult>(resultElement.GetRawText(), WireJsonOptions);

        if (root.TryGetProperty("token", out JsonElement tokenElement) &&
            root.TryGetProperty("channel", out JsonElement channelElement))
        {
            string token = tokenElement.GetString()!;
            string channel = channelElement.GetString()!;

            if (contentStream is not null)
                contentStream.GetChannel(channel).WriteToken(token);

            return null;
        }

        if (root.TryGetProperty("error", out JsonElement errorElement))
            throw new InvalidOperationException($"Inference server error: {errorElement.GetString()}");

        return null;
    }
}
