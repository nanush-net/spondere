using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Spondere.Abstractions.Infrastructure;
using Spondere.Client.Services;

namespace Spondere.Client.Mcp;

/// <summary>Injects the stored MCP access token into outbound HTTP requests and refreshes it when it is close to expiry.</summary>
/// <remarks>
/// Reads the token set from the secret-store entry for one MCP server. Refreshes proactively when the token expires
/// within a minute, and reactively once on a 401 response. A single refresh runs at a time under a lock.
/// </remarks>
internal sealed class McpTokenDelegatingHandler : DelegatingHandler
{
    private static readonly TimeSpan RefreshThreshold = TimeSpan.FromMinutes(1);

    private readonly SecretService _secretService;
    private readonly string _secretKey;
    private readonly ILogger<McpTokenDelegatingHandler> _logger;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly HttpClient _refreshClient = new(new HttpClientHandler());

    /// <summary>Creates the handler bound to one MCP server's secret-store entry.</summary>
    /// <param name="secretService">The credential service the token set is read from and written to.</param>
    /// <param name="secretKey">The key of the secret-store entry holding the credential and tokens.</param>
    /// <param name="logger">The logger for the handler.</param>
    public McpTokenDelegatingHandler(SecretService secretService, string secretKey, ILogger<McpTokenDelegatingHandler> logger)
    {
        _secretService = secretService;
        _secretKey = secretKey;
        _logger = logger;
    }

    /// <summary>Attaches a bearer token to the outgoing request, refreshing it first if it is expired or close to expiry.</summary>
    /// <param name="request">The outgoing request.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    /// <returns>The response from the inner handler.</returns>
    /// <remarks>Reads the token set, refreshes under the refresh lock when needed, attaches the access token, sends, and retries once on a 401.</remarks>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        TokenSet? tokenSet = await ReadTokenSetAsync(cancellationToken).ConfigureAwait(false);

        if (tokenSet is not null
            && tokenSet.ExpiresAt <= DateTimeOffset.UtcNow.Add(RefreshThreshold)
            && tokenSet.RefreshToken is not null)
        {
            await _refreshLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                TokenSet? current = await ReadTokenSetAsync(cancellationToken).ConfigureAwait(false);
                if (current is not null
                    && current.ExpiresAt <= DateTimeOffset.UtcNow.Add(RefreshThreshold)
                    && current.RefreshToken is not null)
                {
                    current = await TryRefreshAsync(current, cancellationToken).ConfigureAwait(false);
                }

                tokenSet = current;
            }
            finally
            {
                _refreshLock.Release();
            }
        }

        if (!string.IsNullOrEmpty(tokenSet?.AccessToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenSet.AccessToken);
        }

        HttpResponseMessage response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.Unauthorized && tokenSet?.RefreshToken is not null)
        {
            await _refreshLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                TokenSet? current = await ReadTokenSetAsync(cancellationToken).ConfigureAwait(false);
                if (current?.RefreshToken is not null)
                {
                    TokenSet? refreshed = await TryRefreshAsync(current, cancellationToken).ConfigureAwait(false);
                    if (refreshed is not null)
                    {
                        response.Dispose();
                        using HttpRequestMessage retry = await CloneRequestAsync(request, cancellationToken).ConfigureAwait(false);
                        retry.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshed.AccessToken);
                        response = await base.SendAsync(retry, cancellationToken).ConfigureAwait(false);
                    }
                }
            }
            finally
            {
                _refreshLock.Release();
            }
        }

        return response;
    }

    /// <summary>Reads and parses the token set from the secret-store entry.</summary>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The token set, or null when the entry holds no usable tokens.</returns>
    private async Task<TokenSet?> ReadTokenSetAsync(CancellationToken ct)
    {
        string? raw = await _secretService.GetAsync(ComponentScope.Client, _secretKey, ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(raw);
            JsonElement root = document.RootElement;

            if (!root.TryGetProperty("tokens", out JsonElement tokens) || tokens.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (!tokens.TryGetProperty("accessToken", out JsonElement accessTokenElement)
                || accessTokenElement.ValueKind != JsonValueKind.String
                || string.IsNullOrEmpty(accessTokenElement.GetString()))
            {
                return null;
            }

            string? refreshToken = tokens.TryGetProperty("refreshToken", out JsonElement refreshElement)
                && refreshElement.ValueKind == JsonValueKind.String
                ? refreshElement.GetString()
                : null;

            if (!tokens.TryGetProperty("expiresAt", out JsonElement expiresElement)
                || expiresElement.ValueKind != JsonValueKind.String
                || !DateTimeOffset.TryParse(expiresElement.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset expiresAt))
            {
                return null;
            }

            string? tokenEndpoint = ReadString(root, "tokenEndpoint");
            string? clientId = ReadString(root, "clientId");
            string? clientSecret = ReadString(root, "clientSecret");
            if (tokenEndpoint is null || clientId is null)
            {
                return null;
            }

            string? resourceUrl = ReadString(root, "resourceUrl");

            return new TokenSet(accessTokenElement.GetString()!, refreshToken, expiresAt, tokenEndpoint, clientId, clientSecret, resourceUrl);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "The stored MCP credential entry for key {SecretKey} is not valid JSON; treating it as having no tokens", _secretKey);
            return null;
        }
    }

    /// <summary>Refreshes the access token at the provider's token endpoint and writes the new set back to the secret store.</summary>
    /// <param name="current">The token set to refresh.</param>
    /// <param name="ct">Cancels the refresh.</param>
    /// <returns>The refreshed token set, or null when the refresh fails.</returns>
    private async Task<TokenSet?> TryRefreshAsync(TokenSet current, CancellationToken ct)
    {
        Dictionary<string, string> parameters = new()
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = current.RefreshToken ?? string.Empty,
            ["client_id"] = current.ClientId,
        };

        // A public client (no secret issued) refreshes without a client_secret.
        if (!string.IsNullOrEmpty(current.ClientSecret))
        {
            parameters["client_secret"] = current.ClientSecret;
        }

        if (!string.IsNullOrWhiteSpace(current.ResourceUrl))
        {
            parameters["resource"] = current.ResourceUrl;
        }

        using HttpResponseMessage response = await _refreshClient.PostAsync(
            current.TokenEndpoint,
            new FormUrlEncodedContent(parameters),
            ct).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("The MCP token refresh for key {SecretKey} failed with status {StatusCode}", _secretKey, (int)response.StatusCode);
            return null;
        }

        string content = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(content);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "The MCP token refresh for key {SecretKey} returned a non-JSON response", _secretKey);
            return null;
        }

        using (document)
        {
        JsonElement root = document.RootElement;

        if (!root.TryGetProperty("access_token", out JsonElement accessTokenElement)
            || accessTokenElement.ValueKind != JsonValueKind.String
            || string.IsNullOrEmpty(accessTokenElement.GetString()))
        {
            _logger.LogWarning("The MCP token refresh for key {SecretKey} returned no access token", _secretKey);
            return null;
        }

        string newAccessToken = accessTokenElement.GetString()!;
        string? newRefreshToken = root.TryGetProperty("refresh_token", out JsonElement refreshElement)
            && refreshElement.ValueKind == JsonValueKind.String
            ? refreshElement.GetString()
            : current.RefreshToken;

        int expiresIn = root.TryGetProperty("expires_in", out JsonElement expiresElement)
            && expiresElement.ValueKind == JsonValueKind.Number
            && expiresElement.TryGetInt32(out int seconds)
                ? seconds
                : 3600;
        DateTimeOffset expiresAt = DateTimeOffset.UtcNow.AddSeconds(expiresIn);

        string? raw = await _secretService.GetAsync(ComponentScope.Client, _secretKey, ct).ConfigureAwait(false);
        JsonObject entry = new();
        if (!string.IsNullOrWhiteSpace(raw))
        {
            try
            {
                entry = JsonNode.Parse(raw) as JsonObject ?? new JsonObject();
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "The stored MCP credential entry for key {SecretKey} is not valid JSON; it will be replaced with the tokens section only", _secretKey);
                entry = new JsonObject();
            }
        }

        entry["tokens"] = new JsonObject
        {
            ["accessToken"] = newAccessToken,
            ["refreshToken"] = newRefreshToken,
            ["expiresAt"] = expiresAt.ToString("O"),
        };

        await _secretService.SetAsync(ComponentScope.Client, _secretKey, entry.ToJsonString(), ct).ConfigureAwait(false);

        return new TokenSet(newAccessToken, newRefreshToken, expiresAt, current.TokenEndpoint, current.ClientId, current.ClientSecret, current.ResourceUrl);
        }
    }

    private static async Task<HttpRequestMessage> CloneRequestAsync(HttpRequestMessage original, CancellationToken ct)
    {
        HttpRequestMessage clone = new(original.Method, original.RequestUri)
        {
            Version = original.Version,
        };

        foreach (KeyValuePair<string, IEnumerable<string>> header in original.Headers)
        {
            clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        if (original.Content is not null)
        {
            byte[] body = await original.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
            ByteArrayContent content = new(body);
            if (original.Content.Headers.ContentType is not null)
            {
                content.Headers.ContentType = original.Content.Headers.ContentType;
            }

            foreach (KeyValuePair<string, IEnumerable<string>> header in original.Content.Headers)
            {
                if (header.Key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                content.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            clone.Content = content;
        }

        return clone;
    }

    private static string? ReadString(JsonElement root, string propertyName)
        => root.TryGetProperty(propertyName, out JsonElement element) && element.ValueKind == JsonValueKind.String
            ? element.GetString()
            : null;

    /// <summary>The token set stored in the secret-store entry, with the provider details needed to refresh it.</summary>
    /// <param name="AccessToken">The access token to send as a bearer token.</param>
    /// <param name="RefreshToken">The refresh token, when the provider issued one.</param>
    /// <param name="ExpiresAt">The instant the access token expires.</param>
    /// <param name="TokenEndpoint">The provider's token endpoint used for refresh.</param>
    /// <param name="ClientId">The OAuth client id.</param>
    /// <param name="ClientSecret">The OAuth client secret, or null for a public client.</param>
    /// <param name="ResourceUrl">The RFC 8707 resource indicator for the protected resource, sent on refresh when present.</param>
    internal sealed record TokenSet(string AccessToken, string? RefreshToken, DateTimeOffset ExpiresAt, string TokenEndpoint, string ClientId, string? ClientSecret, string? ResourceUrl = null);
}
