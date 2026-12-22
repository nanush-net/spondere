using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Spondere.Inference;

/// <summary>Probes a provider for the models it reports.</summary>
/// <remarks>
/// The probe is the same GET in every environment: OpenAI-shape <c>GET /v1/models</c>, authenticated the same
/// way the chat dispatch authenticates (Bearer). Providers that do not serve a list (Bedrock, Vertex native;
/// Anthropic is out of scope for now) answer with a failure the caller renders as free-text fallback.
/// <para>
/// Base URLs are normalized before probing: a trailing slash is dropped, then candidates are tried in order -
/// <c>{base}/v1/models</c>, then <c>{base}/models</c> (the second serves bases that already end in a version
/// segment). A candidate that answers 401/403 ends the probe - a second URL would answer the same way.
/// A candidate that answers 2xx with a parseable list wins. Anything else falls through to the next candidate.
/// </para>
/// <para>
/// This is a plain HTTPS GET with no cookies, no redirect following, and a hard timeout; the credential is
/// sent only to the configured provider address. The credential is never logged.
/// </para>
/// </remarks>
public sealed class ProviderModelProbe
{
    // A provider with more models than this in a ~1 MB body is not a list anyone scrolls; the cap keeps a
    // hostile or broken response from being buffered into memory unboundedly.
    private const int MaxResponseBytes = 1_048_576;

    private static readonly string[] CandidateSuffixes = ["/v1/models", "/models"];

    private readonly HttpClient _httpClient;
    private readonly ILogger<ProviderModelProbe> _logger;

    /// <summary>Creates the probe.</summary>
    /// <param name="httpClient">Transport for the probe calls. Must not follow redirects.</param>
    /// <param name="logger">Diagnostic log for probe attempts.</param>
    public ProviderModelProbe(HttpClient httpClient, ILogger<ProviderModelProbe> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    /// <summary>Asks a provider which models it reports.</summary>
    /// <param name="baseUrl">The provider's base URL, as stored on the provider entry.</param>
    /// <param name="apiKey">The provider's credential, or null when the provider needs none.</param>
    /// <param name="cancellationToken">Cancels the probe.</param>
    /// <returns>The outcome: the model ids on success, or a typed failure the caller can render. Never null.</returns>
    public async Task<ModelListResult> ProbeAsync(string baseUrl, string? apiKey, CancellationToken cancellationToken)
    {
        string root = baseUrl.TrimEnd('/');
        List<string> tried = [];
        string? serverError = null;

        foreach (string suffix in CandidateSuffixes)
        {
            string url = root + suffix;
            tried.Add(url);

            CandidateOutcome outcome = await TryCandidateAsync(url, apiKey, cancellationToken);

            if (outcome.Final is not null)
                return outcome.Final;

            if (outcome.ServerErrorStatus is { } status)
                serverError = $"{url} answered {status}";
        }

        return serverError is not null
            ? ModelListResult.Failed(ModelListOutcome.Unexpected,
                $"The provider could not list its models ({serverError}).")
            : ModelListResult.Failed(ModelListOutcome.NotFound,
                $"No model list endpoint at {string.Join(" or ", tried)}. Type the model id instead.");
    }

    /// <summary>One candidate's attempt. A final result ends the probe; anything else tries the next candidate.</summary>
    private readonly record struct CandidateOutcome(ModelListResult? Final, int? ServerErrorStatus);

    /// <summary>Probes one candidate URL.</summary>
    private async Task<CandidateOutcome> TryCandidateAsync(
        string url, string? apiKey, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd("application/json");

        if (!string.IsNullOrEmpty(apiKey))
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey);

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            // A caller-initiated cancel is not an unreachable provider; let it propagate.
            cancellationToken.ThrowIfCancellationRequested();
            _logger.LogInformation("Model probe of {Url} failed: {Reason}", url, exception.Message);
            return new CandidateOutcome(ModelListResult.Failed(
                ModelListOutcome.Unreachable,
                $"Could not reach {url} ({exception.Message}). Check the provider's base URL."), null);
        }

        using (response)
        {
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return new CandidateOutcome(ModelListResult.Failed(
                    ModelListOutcome.Unauthorized,
                    "The provider rejected the credential. Check the provider entry's credential."), null);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogInformation("Model probe of {Url} answered {Status}", url, (int)response.StatusCode);
                return new CandidateOutcome(null, (int)response.StatusCode);
            }

            byte[]? body = await ReadCappedAsync(response, cancellationToken);
            if (body is null)
                return new CandidateOutcome(ModelListResult.Failed(
                    ModelListOutcome.Unexpected,
                    $"The provider's answer from {url} exceeded {MaxResponseBytes / 1024} KB."), null);

            return new CandidateOutcome(ParseModels(url, body), null);
        }
    }

    /// <summary>Reads a response body up to the cap. Null when the provider exceeds it.</summary>
    private static async Task<byte[]?> ReadCappedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using MemoryStream buffer = new();
        byte[] chunk = new byte[81920];
        int total = 0;

        while (true)
        {
            int read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0)
                return buffer.ToArray();

            total += read;
            if (total > MaxResponseBytes)
                return null;

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }
    }

    /// <summary>Reads model ids from an OpenAI-shape <c>{ "data": [ { "id": ... } ] }</c> body.</summary>
    private static ModelListResult ParseModels(string url, byte[] body)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(body);

            if (!document.RootElement.TryGetProperty("data", out JsonElement data) || data.ValueKind != JsonValueKind.Array)
                return ModelListResult.Failed(
                    ModelListOutcome.Unexpected,
                    $"The response from {url} carries no 'data' array.");

            List<string> ids = [];
            foreach (JsonElement entry in data.EnumerateArray())
            {
                if (entry.ValueKind == JsonValueKind.Object
                    && entry.TryGetProperty("id", out JsonElement id)
                    && id.ValueKind == JsonValueKind.String
                    && id.GetString() is { Length: > 0 } value)
                {
                    ids.Add(value);
                }
            }

            return ModelListResult.Found(ids);
        }
        catch (JsonException)
        {
            return ModelListResult.Failed(
                ModelListOutcome.Unexpected,
                $"The response from {url} is not JSON.");
        }
    }
}
