using System.Net.Http;
using System.Text;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Inference;

/// <summary>Dispatches inference requests to the provider and endpoint a resolved request names.</summary>
/// <remarks>
/// Transport only. The provider, the endpoint, and the credential all come from the resolved
/// <see cref="LlmInferenceRequest"/>: this class resolves the adapter by the request endpoint's key, reads
/// the credential for the provider, and sends to the provider's base URL. It holds no provider
/// configuration, so one instance serves every provider on the host.
/// The adapter owns serialization, the request path, authentication headers, and response parsing.
/// Reading the credential per call is what keeps a credential change effective without a restart.
/// </remarks>
public sealed class InferenceDispatcher : IInferenceDispatcher
{
    private readonly HttpClient _httpClient;
    private readonly IInferenceAdapterRegistry _adapters;
    private readonly ISecretStore _secrets;
    private readonly ILogger<InferenceDispatcher> _logger;
    private readonly string _dumpsDirectory;

    private readonly bool _dumpRequestBodyJson = false;

    /// <summary>Creates a dispatcher.</summary>
    /// <param name="httpClient">Transport for the provider call. Shared across every endpoint on the host.</param>
    /// <param name="adapters">Registry resolving an adapter by the key an endpoint entry names.</param>
    /// <param name="secrets">Credential store for the provider being dispatched to.</param>
    /// <param name="logger">Logger for dispatch diagnostics.</param>
    /// <param name="dumpsDirectory">Directory the request-body dump is written to. Created on first use.</param>
    public InferenceDispatcher(
        HttpClient httpClient,
        IInferenceAdapterRegistry adapters,
        ISecretStore secrets,
        ILogger<InferenceDispatcher> logger,
        string dumpsDirectory)
    {
        _httpClient = httpClient;
        _adapters = adapters;
        _secrets = secrets;
        _logger = logger;
        _dumpsDirectory = dumpsDirectory;
    }

    /// <summary>Invokes inference and returns the structured result.</summary>
    /// <remarks>
    /// Response headers are read before the body, so tokens reach the content stream while the body is still
    /// arriving. A failure raised by the adapter, such as an unsupported content type, propagates to the caller
    /// unchanged.
    /// </remarks>
    /// <param name="request">The composed inference request. Its model reference must be resolved.</param>
    /// <param name="contentStream">Stream to receive live tokens, or null when the caller wants no live content.</param>
    /// <param name="cancellationToken">Cancels the dispatch.</param>
    /// <returns>The provider's result. The result carries the response content and, when the provider supplies it, reasoning content and a finish reason.</returns>
    /// <exception cref="InvalidOperationException">The model reference carries no provider, the provider's or the endpoint's reference is unresolved, or the endpoint's adapter key is not registered.</exception>
    /// <exception cref="HttpRequestException">The provider returns a non-success status code (the message carries the provider's response body), or the connection fails.</exception>
    /// <exception cref="System.Text.Json.JsonException">A chunk of the provider's stream is not valid JSON.</exception>
    /// <exception cref="OperationCanceledException">The dispatch is cancelled.</exception>
    public async Task<InferenceResult> InvokeAsync(LlmInferenceRequest request, IContentStream? contentStream, CancellationToken cancellationToken)
    {
        ProviderRef provider = request.Model.Provider
            ?? throw new InvalidOperationException(
                $"Model '{request.Model}' carries no provider. The model reference was used before config resolution.");

        if (string.IsNullOrWhiteSpace(provider.BaseUrl))
            throw new InvalidOperationException(
                $"Provider '{provider.PoolEntryId}' carries no base URL. The provider reference was used before config resolution.");

        EndpointRef endpoint = request.Endpoint;
        if (string.IsNullOrWhiteSpace(endpoint.AdapterKey))
            throw new InvalidOperationException(
                $"Endpoint '{endpoint.PoolEntryId}' carries no adapter key. The endpoint reference was used before config resolution.");

        IInferenceAdapter adapter = _adapters.Resolve(endpoint.AdapterKey);

        string? apiKey = await _secrets.GetAsync(
            EntryIdOf(provider), cancellationToken);

        // A stored base URL may carry a trailing slash; the adapter path starts with one.
        string url = provider.BaseUrl.TrimEnd('/') + adapter.RequestPath;

        return await SendAsync(request, adapter, apiKey, url, contentStream, cancellationToken);
    }

    /// <summary>Dispatches the serialized body to the provider.</summary>
    private async Task<InferenceResult> SendAsync(LlmInferenceRequest request, IInferenceAdapter adapter, string? apiKey, string url, IContentStream? contentStream, CancellationToken cancellationToken)
    {
        string requestBody = adapter.SerializeRequest(request);

        _logger.LogInformation(
            "Dispatching inference to {Url} for model {Model} through adapter {Adapter}",
            url, request.Model.ProviderModelId, request.Endpoint.AdapterKey);

        if(_dumpRequestBodyJson)
            DumpRequestBody(requestBody, request.Model.ProviderModelId);

        using StringContent body = new(requestBody, Encoding.UTF8, "application/json");
        using HttpRequestMessage httpRequest = new(HttpMethod.Post, url) { Content = body };

        foreach (KeyValuePair<string, string> header in adapter.RequestHeaders(apiKey))
            httpRequest.Headers.TryAddWithoutValidation(header.Key, header.Value);

        using HttpResponseMessage response = await _httpClient.SendAsync(
            httpRequest,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            // The provider explains the refusal in the body (e.g. which limit was hit), so read it before
            // throwing - EnsureSuccessStatusCode would drop it.
            string detail = await response.Content.ReadAsStringAsync(cancellationToken);
            string reason = detail.Trim();
            if (reason.Length == 0)
                reason = response.ReasonPhrase ?? "the provider returned no response body";

            throw new HttpRequestException(
                $"Inference request failed ({(int)response.StatusCode} {response.ReasonPhrase}): {reason}",
                inner: null,
                response.StatusCode);
        }

        using Stream responseStream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using StreamReader reader = new(responseStream);

        return await adapter.ParseStreamingResponseAsync(reader, contentStream, cancellationToken);
    }

    /// <summary>Writes the serialized request body into the configured dumps directory for inspection.</summary>
    /// <remarks>
    /// Debug aid: one file per dispatch, timestamped and tagged with the provider model id, so a turn can be
    /// matched to the body that produced it. A write failure is swallowed because a diagnostic must never
    /// break the inference it is observing.
    /// </remarks>
    /// <param name="requestBody">The body exactly as it is sent to the provider.</param>
    /// <param name="providerModelId">The provider model id, used in the file name.</param>
    private void DumpRequestBody(string requestBody, string providerModelId)
    {
        try
        {
            Directory.CreateDirectory(_dumpsDirectory);

            string safeModel = string.Concat(providerModelId.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            string path = Path.Combine(
                _dumpsDirectory,
                $"request-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss-fff}-{safeModel}.json");

            File.WriteAllText(path, requestBody);

            _logger.LogInformation("Dumped inference request body to {Path}", path);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Could not dump the inference request body");
        }
    }

    /// <summary>Reads the unqualified entry id from a qualified provider reference.</summary>
    /// <remarks>Credentials are keyed by entry id, so the scope prefix is dropped here and nowhere else.</remarks>
    /// <param name="provider">The resolved provider reference.</param>
    /// <returns>The entry id the credential is stored under. Never null.</returns>
    /// <exception cref="InvalidOperationException">The reference id is not qualified.</exception>
    private static string EntryIdOf(ProviderRef provider)
    {
        if (PoolReferenceId.TrySplit(provider.PoolEntryId, out _, out string entryId))
            return entryId;

        throw new InvalidOperationException(
            $"Provider reference '{provider.PoolEntryId}' is not qualified. The provider reference was used before config resolution.");
    }
}
