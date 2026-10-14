using System.Net.Http;
using System.Text;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Inference;

namespace Spondere.Inference;

// Single inference dispatcher class. Endpoint URL is config, not a type
// distinction. Used by both local pool (client direct to localhost) and
// server pool (server dispatches to provider).
// The adapter is injected - swap providers by registering a different
// IInferenceAdapter implementation.
public sealed class InferenceDispatcher : IInferenceDispatcher
{
    private readonly HttpClient _httpClient;
    private readonly string _endpoint;
    private readonly IInferenceAdapter _adapter;
    private readonly ILogger<InferenceDispatcher> _logger;

    public InferenceDispatcher(HttpClient httpClient, string endpoint, IInferenceAdapter adapter, ILogger<InferenceDispatcher> logger)
    {
        _httpClient = httpClient;
        _endpoint = endpoint;
        _adapter = adapter;
        _logger = logger;
    }

    public async Task<InferenceResult> InvokeAsync(LlmInferenceRequest request, IContentStream? contentStream, CancellationToken cancellationToken)
    {
        string json = _adapter.SerializeRequest(request);
        string url = $"{_endpoint}{_adapter.RequestPath}";

        _logger.LogInformation("Dispatching inference to {Url} for model {Model}", url, request.Model.ProviderModelId);

        using StringContent body = new(json, Encoding.UTF8, "application/json");
        using HttpRequestMessage httpRequest = new(HttpMethod.Post, url) { Content = body };

        using HttpResponseMessage response = await _httpClient.SendAsync(
            httpRequest,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        using Stream responseStream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using StreamReader reader = new(responseStream);

        return await _adapter.ParseStreamingResponseAsync(reader, contentStream, cancellationToken);
    }
}
