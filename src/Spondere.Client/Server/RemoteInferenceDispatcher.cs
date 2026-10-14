using System.Net.Http;
using System.Text;
using System.Text.Json;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Inference;

namespace Spondere.Client.Server;

// IInferenceDispatcher over HTTP to the Spondere server. Sends LlmInferenceRequest
// to POST /inference, reads newline-delimited JSON token stream, routes tokens
// to IContentStream channels by kind. On disconnect: reconnects via GET
// /inference/{requestId}/stream?from={cursor} and continues.
//
// Singleton-safe: holds only immutable config (_httpClient, _serverUrl,
// _userId). All per-invocation state lives as locals inside InvokeAsync.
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
    private readonly string _userId;

    // Per-invocation cursor state. Survives across the disconnect/reconnect
    // boundary so the client resumes from the correct position. One per
    // InvokeAsync call - concurrency-safe.
    private sealed class StreamState
    {
        public int Cursor;
    }

    private enum StreamReadOutcome
    {
        Result,
        Disconnected
    }

    internal RemoteInferenceDispatcher(HttpClient httpClient, string serverUrl, string userId)
    {
        _httpClient = httpClient;
        _serverUrl = serverUrl;
        _userId = userId;
    }

    public async Task<InferenceResult> InvokeAsync(LlmInferenceRequest request, IContentStream? contentStream, CancellationToken cancellationToken)
    {
        (string requestId, Stream responseStream) = await PostRequestAsync(request, cancellationToken);

        StreamState state = new();

        var (outcome, result) = await ReadStreamAsync(responseStream, contentStream, state, cancellationToken);

        if (outcome == StreamReadOutcome.Result)
            return result!;

        // Disconnected - reconnect from where we left off.
        return await ReconnectAsync(requestId, contentStream, state, cancellationToken);
    }

    // POST the LlmInferenceRequest to the server. Returns the request ID
    // (for reconnect) and the response stream to read tokens from.
    private async Task<(string requestId, Stream responseStream)> PostRequestAsync(
        LlmInferenceRequest request,
        CancellationToken cancellationToken)
    {
        string json = JsonSerializer.Serialize(request, RequestJsonOptions);

        using StringContent body = new(json, Encoding.UTF8, "application/json");
        using HttpRequestMessage httpRequest = new(HttpMethod.Post, $"{_serverUrl}/inference") { Content = body };
        httpRequest.Headers.Add("User-Id", _userId);

        // HttpResponseMessage is not disposed here because the response stream
        // needs to stay open for the caller to read. The caller disposes via
        // the StreamReader wrapping it.
        HttpResponseMessage response = await _httpClient.SendAsync(
            httpRequest,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        string? requestId = null;
        if (response.Headers.TryGetValues("Request-Id", out var ids))
            requestId = ids.FirstOrDefault();

        if (requestId is null)
            throw new InvalidOperationException("Server did not return Request-Id header.");

        Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return (requestId, stream);
    }

    // Read a stream line-by-line, routing tokens to IContentStream channels.
    // Returns Disconnected on stream end or IOException (reconnect-worthy).
    // Throws on internal errors (server error line, malformed JSON) - these
    // are bugs, not disconnects, and propagate to LlmNode as NodeResult.Failed.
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

    // Reconnect with backoff after a stream drop. Each retry reads from
    // the cursor position in state, advancing it as lines are consumed.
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

                // Disconnected again - retry from updated cursor.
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

    // Open a GET reconnect stream from the given cursor position.
    private async Task<Stream> OpenReconnectStreamAsync(string requestId, int from, CancellationToken cancellationToken)
    {
        using HttpRequestMessage httpRequest = new(HttpMethod.Get, $"{_serverUrl}/inference/{requestId}/stream?from={from}");
        httpRequest.Headers.Add("User-Id", _userId);

        HttpResponseMessage response = await _httpClient.SendAsync(
            httpRequest,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            throw new InvalidOperationException($"Inference session '{requestId}' not found or already completed.");

        response.EnsureSuccessStatusCode();

        return await response.Content.ReadAsStreamAsync(cancellationToken);
    }

    // Parse one wire-format line. Token lines route to IContentStream channels.
    // Result lines return the InferenceResult. Error lines throw.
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
                await contentStream.GetChannel(channel).WriteTokenAsync(token);

            return null;
        }

        if (root.TryGetProperty("error", out JsonElement errorElement))
            throw new InvalidOperationException($"Inference server error: {errorElement.GetString()}");

        return null;
    }
}