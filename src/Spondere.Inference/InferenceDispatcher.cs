using System.Net.Http;
using System.Text;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Inference;

namespace Spondere.Inference;

/// <summary>Dispatches inference requests to a provider endpoint over HTTP.</summary>
/// <remarks>
/// One dispatcher serves both pools: the endpoint URL is configuration, not a type distinction. A local pool
/// points the endpoint at localhost; a server pool points it at a provider.
/// The dispatcher owns transport; the adapter owns serialization, the request path, and response parsing. The
/// adapter is injected, so swapping providers means registering a different <see cref="IInferenceAdapter"/>
/// implementation.
/// </remarks>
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

    /// <summary>Invokes inference and returns the structured result.</summary>
    /// <remarks>
    /// Sends the adapter's serialized request to the endpoint and parses the streaming response. Response
    /// headers are read before the body, so tokens reach the content stream while the body is still arriving.
    /// A failure raised by the adapter, such as an unsupported content type, propagates to the caller
    /// unchanged.
    /// </remarks>
    /// <returns>The provider's result. The result carries the response content and, when the provider supplies it, reasoning content and a finish reason.</returns>
    /// <exception cref="HttpRequestException">The provider returns a non-success status code, or the connection fails.</exception>
    /// <exception cref="System.Text.Json.JsonException">A chunk of the provider's stream is not valid JSON.</exception>
    /// <exception cref="OperationCanceledException">The dispatch is cancelled.</exception>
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
