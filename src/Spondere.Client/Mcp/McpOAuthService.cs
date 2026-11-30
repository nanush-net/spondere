using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OAuth;
using Spondere.Abstractions.Infrastructure;
using Spondere.Client.Services;
using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Client.Mcp;

/// <summary>Coordinates the MCP OAuth flow for one server: status, authorization challenge, token persistence, and logout.</summary>
/// <remarks>Owns the orchestration. The handler owns the middleware integration; the delegating handler owns token injection.</remarks>
internal sealed class McpOAuthService
{
    private readonly IEntityStore<McpServerDefinition> _serverStore;
    private readonly SecretService _secretService;
    private readonly HttpClient _metadataClient;
    private readonly ILogger<McpOAuthService> _logger;

    /// <summary>Creates the service.</summary>
    /// <param name="serverStore">The store holding the MCP server definitions.</param>
    /// <param name="secretService">The credential service the per-server secret entry is read from and written to.</param>
    /// <param name="metadataClient">The HTTP client used to fetch the provider metadata documents.</param>
    /// <param name="logger">The logger for the service.</param>
    public McpOAuthService(
        IEntityStore<McpServerDefinition> serverStore,
        SecretService secretService,
        HttpClient metadataClient,
        ILogger<McpOAuthService> logger)
    {
        _serverStore = serverStore;
        _secretService = secretService;
        _metadataClient = metadataClient;
        _logger = logger;
    }

    /// <summary>Reports whether the server holds usable tokens, along with credential presence and token expiry.</summary>
    /// <param name="serverId">The id of the MCP server to check.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The authorization status, credential presence, and token expiry for the server.</returns>
    public async Task<McpAuthStatusResponse> GetAuthStatusAsync(string serverId, CancellationToken ct)
    {
        string key = SecretKeyFor(serverId);
        string? raw = await _secretService.GetAsync(ComponentScope.Local, key, ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new McpAuthStatusResponse(McpAuthStatus.NotAuthorized, false, false);
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(raw);
            JsonElement root = document.RootElement;

            bool hasClientId = ReadNonEmptyString(root, "clientId") is not null;
            bool hasClientSecret = ReadNonEmptyString(root, "clientSecret") is not null;

            if (!root.TryGetProperty("tokens", out JsonElement tokensElement)
                || tokensElement.ValueKind != JsonValueKind.Object
                || !tokensElement.TryGetProperty("accessToken", out JsonElement accessToken)
                || accessToken.ValueKind != JsonValueKind.String
                || string.IsNullOrEmpty(accessToken.GetString()))
            {
                return new McpAuthStatusResponse(McpAuthStatus.NotAuthorized, hasClientId, hasClientSecret);
            }

            bool hasRefreshToken = tokensElement.TryGetProperty("refreshToken", out JsonElement refreshToken)
                && refreshToken.ValueKind == JsonValueKind.String
                && !string.IsNullOrEmpty(refreshToken.GetString());

            DateTimeOffset? expiresAt = null;
            if (tokensElement.TryGetProperty("expiresAt", out JsonElement expiresElement)
                && expiresElement.ValueKind == JsonValueKind.String
                && DateTimeOffset.TryParse(expiresElement.GetString(), out DateTimeOffset parsedExpiry))
            {
                expiresAt = parsedExpiry;
            }

            McpAuthStatus status = expiresAt is not null && expiresAt <= DateTimeOffset.UtcNow
                ? (hasRefreshToken ? McpAuthStatus.Authorized : McpAuthStatus.Expired)
                : McpAuthStatus.Authorized;

            return new McpAuthStatusResponse(status, hasClientId, hasClientSecret);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "The stored MCP credential entry for key {SecretKey} is not valid JSON", key);
            return new McpAuthStatusResponse(McpAuthStatus.NotAuthorized, false, false);
        }
    }

    /// <summary>Starts the OAuth authorization flow for the server.</summary>
    /// <param name="serverId">The id of the MCP server to authorize.</param>
    /// <param name="httpContext">The HTTP context the challenge is issued on.</param>
    /// <param name="ct">Cancels the discovery and challenge.</param>
    /// <remarks>Discovers the provider's endpoints via the server's protected-resource metadata, persists them, then challenges with the MCP OAuth scheme.</remarks>
    public async Task TriggerAuthAsync(string serverId, HttpContext httpContext, CancellationToken ct)
    {
        string key = SecretKeyFor(serverId);
        string? raw = await _secretService.GetAsync(ComponentScope.Local, key, ct).ConfigureAwait(false);

        string? clientId = null;
        string? clientSecret = null;
        JsonObject entry = new();
        if (!string.IsNullOrWhiteSpace(raw))
        {
            try
            {
                if (JsonNode.Parse(raw) is JsonObject parsed)
                {
                    entry = parsed;
                    clientId = entry["clientId"]?.GetValue<string>();
                    clientSecret = entry["clientSecret"]?.GetValue<string>();
                }
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "The stored MCP credential entry for key {SecretKey} is not valid JSON", key);
            }
        }

        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
        {
            throw new InvalidOperationException($"No OAuth credentials stored for MCP server {serverId}.");
        }

        McpServerDefinition? server = await _serverStore.ReadAsync(serverId, ct).ConfigureAwait(false);
        if (server is null)
        {
            throw new InvalidOperationException($"No MCP server definition holds the id '{serverId}'.");
        }

        string? serverUrl = server.ServerUrl?.TrimEnd('/');
        if (string.IsNullOrWhiteSpace(serverUrl))
        {
            throw new InvalidOperationException($"The MCP server '{serverId}' has no server URL.");
        }

        // The MCP spec says servers MUST return a WWW-Authenticate header on 401
        // with a resource_metadata URL pointing at the PRM document. This is the
        // authoritative discovery method - prefer it over well-known guessing.
        string? prmUrl = null;
        string? wwwAuthenticateScope = null;

        try
        {
            using HttpResponseMessage probeResponse = await _metadataClient.GetAsync(serverUrl, ct).ConfigureAwait(false);
            if (probeResponse.Headers.TryGetValues("WWW-Authenticate", out IEnumerable<string>? authHeaders))
            {
                foreach (string header in authHeaders)
                {
                    prmUrl ??= ReadQuotedHeaderValue(header, "resource_metadata=");
                    wwwAuthenticateScope ??= ReadQuotedHeaderValue(header, "scope=");
                }
            }
        }
        catch (HttpRequestException)
        {
            // The probe failed (server returned an error or is unreachable).
            // Fall through to well-known discovery.
        }

        if (prmUrl is null)
        {
            // RFC 9728: the well-known segment is inserted between the host and the resource path.
            // "https://host/mcp/v1" -> "https://host/.well-known/oauth-protected-resource/mcp/v1"
            // "https://host"        -> "https://host/.well-known/oauth-protected-resource"
            Uri serverUri = new(serverUrl);
            prmUrl = serverUri.AbsolutePath == "/" || string.IsNullOrEmpty(serverUri.AbsolutePath)
                ? $"{serverUri.Scheme}://{serverUri.Authority}/.well-known/oauth-protected-resource"
                : $"{serverUri.Scheme}://{serverUri.Authority}/.well-known/oauth-protected-resource{serverUri.AbsolutePath}";
        }

        JsonDocument prmDocument;
        try
        {
            prmDocument = await ReadJsonAsync(prmUrl, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException) when (prmUrl is not null)
        {
            // The path-inserted well-known URL failed. Try the root well-known.
            Uri serverUri = new(serverUrl);
            string rootPrmUrl = $"{serverUri.Scheme}://{serverUri.Authority}/.well-known/oauth-protected-resource";

            if (prmUrl == rootPrmUrl)
            {
                // Already tried root - nothing left to try.
                throw;
            }

            prmUrl = rootPrmUrl;
            prmDocument = await ReadJsonAsync(prmUrl, ct).ConfigureAwait(false);
        }

        using (prmDocument)
        {
        if (!prmDocument.RootElement.TryGetProperty("authorization_servers", out JsonElement authServers)
            || authServers.ValueKind != JsonValueKind.Array
            || authServers.GetArrayLength() == 0)
        {
            throw new InvalidOperationException("The MCP server's protected resource metadata did not list an authorization server.");
        }

        List<string> prmScopes = ReadScopesSupported(prmDocument.RootElement);

        string authServerUri = authServers[0].GetString()
            ?? throw new InvalidOperationException("The MCP server's protected resource metadata listed an empty authorization server URI.");
        authServerUri = authServerUri.TrimEnd('/');

        string asMetadataUrl = $"{authServerUri}/.well-known/oauth-authorization-server";
        using JsonDocument asDocument = await ReadJsonAsync(asMetadataUrl, ct).ConfigureAwait(false);
        JsonElement asRoot = asDocument.RootElement;

        // RFC 8414 Section 3.1: the issuer in the metadata MUST match the URL it
        // was fetched from. This prevents metadata spoofing, where a tampered
        // response points the client at attacker-controlled endpoints.
        if (asRoot.TryGetProperty("issuer", out JsonElement issuerElement)
            && issuerElement.ValueKind == JsonValueKind.String
            && issuerElement.GetString() is { } issuerValue
            && !string.Equals(issuerValue, authServerUri, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"The authorization server metadata issuer '{issuerValue}' does not match the expected issuer '{authServerUri}'.");
        }

        string? authorizationEndpoint = asRoot.TryGetProperty("authorization_endpoint", out JsonElement authEndpointElement)
            && authEndpointElement.ValueKind == JsonValueKind.String
            ? authEndpointElement.GetString()
            : null;
        string? tokenEndpoint = asRoot.TryGetProperty("token_endpoint", out JsonElement tokenEndpointElement)
            && tokenEndpointElement.ValueKind == JsonValueKind.String
            ? tokenEndpointElement.GetString()
            : null;

        if (string.IsNullOrWhiteSpace(authorizationEndpoint) || string.IsNullOrWhiteSpace(tokenEndpoint))
        {
            throw new InvalidOperationException("The authorization server metadata is missing the authorization or token endpoint.");
        }

        EnsureSecureEndpoint(authorizationEndpoint, "authorization endpoint");
        EnsureSecureEndpoint(tokenEndpoint, "token endpoint");

        List<string> asScopes = ReadScopesSupported(asRoot);
        List<string> scopes = !string.IsNullOrWhiteSpace(wwwAuthenticateScope)
            ? SplitScopes(wwwAuthenticateScope)
            : prmScopes.Count > 0
                ? prmScopes
                : asScopes;

        entry["tokenEndpoint"] = tokenEndpoint;
        entry["authorizationEndpoint"] = authorizationEndpoint;
        entry["scopes"] = new JsonArray(scopes.Select(s => (JsonNode)JsonValue.Create(s)!).ToArray());

        await _secretService.SetAsync(ComponentScope.Local, key, entry.ToJsonString(), ct).ConfigureAwait(false);

        AuthenticationProperties properties = new()
        {
            RedirectUri = $"/auth/mcp/complete?serverId={serverId}",
        };
        properties.Items["serverId"] = serverId;
        properties.Items["clientId"] = clientId;
        properties.Items["clientSecret"] = clientSecret;
        properties.Items["authEndpoint"] = authorizationEndpoint;
        properties.Items["tokenEndpoint"] = tokenEndpoint;
        properties.Items["scopes"] = string.Join(" ", scopes);
        properties.Items["accessType"] = "offline";

        await httpContext.ChallengeAsync("McpOAuth", properties).ConfigureAwait(false);
        }
    }

    /// <summary>Persists the tokens from a completed authorization into the server's secret entry.</summary>
    /// <param name="serverId">The id of the MCP server the tokens belong to.</param>
    /// <param name="tokenResponse">The token response from the provider.</param>
    /// <param name="ct">Cancels the write.</param>
    public async Task PersistTokensAsync(string serverId, OAuthTokenResponse tokenResponse, CancellationToken ct)
    {
        string key = SecretKeyFor(serverId);
        string? raw = await _secretService.GetAsync(ComponentScope.Local, key, ct).ConfigureAwait(false);
        JsonObject entry = ReadEntry(raw, key);

        DateTimeOffset expiresAt = tokenResponse.ExpiresIn is not null
            && int.TryParse(tokenResponse.ExpiresIn, out int expiresInSeconds)
                ? DateTimeOffset.UtcNow.AddSeconds(expiresInSeconds)
                : DateTimeOffset.UtcNow.AddHours(1);

        entry["tokens"] = new JsonObject
        {
            ["accessToken"] = tokenResponse.AccessToken,
            ["refreshToken"] = tokenResponse.RefreshToken,
            ["expiresAt"] = expiresAt.ToString("O"),
        };

        await _secretService.SetAsync(ComponentScope.Local, key, entry.ToJsonString(), ct).ConfigureAwait(false);
    }

    /// <summary>Removes the stored tokens for the server, keeping its credentials and endpoints.</summary>
    /// <param name="serverId">The id of the MCP server to log out.</param>
    /// <param name="ct">Cancels the write.</param>
    public async Task LogoutAsync(string serverId, CancellationToken ct)
    {
        string key = SecretKeyFor(serverId);
        string? raw = await _secretService.GetAsync(ComponentScope.Local, key, ct).ConfigureAwait(false);
        JsonObject entry = ReadEntry(raw, key);

        entry.Remove("tokens");

        await _secretService.SetAsync(ComponentScope.Local, key, entry.ToJsonString(), ct).ConfigureAwait(false);
    }

    /// <summary>Validates that an OAuth endpoint uses HTTPS, allowing HTTP only for loopback addresses.</summary>
    /// <param name="endpoint">The endpoint URL to validate.</param>
    /// <param name="fieldName">The name of the endpoint field, used in the error message.</param>
    /// <exception cref="InvalidOperationException">Thrown when the endpoint is not HTTPS and not a loopback address.</exception>
    private static void EnsureSecureEndpoint(string endpoint, string fieldName)
    {
        if (Uri.TryCreate(endpoint, UriKind.Absolute, out Uri? uri))
        {
            if (uri.Scheme == Uri.UriSchemeHttps)
            {
                return;
            }

            if (uri.Scheme == Uri.UriSchemeHttp
                && (uri.Host == "localhost" || uri.Host == "127.0.0.1" || uri.Host == "[::1]"))
            {
                return;
            }
        }

        throw new InvalidOperationException($"The {fieldName} '{endpoint}' must use HTTPS (HTTP is allowed only for loopback addresses).");
    }

    private static string? ReadQuotedHeaderValue(string header, string parameterName)
    {
        int index = header.IndexOf(parameterName, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return null;
        }

        int valueStart = index + parameterName.Length;
        if (valueStart >= header.Length || header[valueStart] != '"')
        {
            return null;
        }

        int valueEnd = header.IndexOf('"', valueStart + 1);
        if (valueEnd <= valueStart + 1)
        {
            return null;
        }

        return header.Substring(valueStart + 1, valueEnd - valueStart - 1);
    }

    private static List<string> ReadScopesSupported(JsonElement root)
    {
        List<string> scopes = new();
        if (root.TryGetProperty("scopes_supported", out JsonElement scopesElement)
            && scopesElement.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement scope in scopesElement.EnumerateArray())
            {
                if (scope.ValueKind == JsonValueKind.String && scope.GetString() is { Length: > 0 } value)
                {
                    scopes.Add(value);
                }
            }
        }

        return scopes;
    }

    private static List<string> SplitScopes(string scopeValue)
        => scopeValue.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private static string? ReadNonEmptyString(JsonElement root, string propertyName)
        => root.TryGetProperty(propertyName, out JsonElement element)
            && element.ValueKind == JsonValueKind.String
            && !string.IsNullOrEmpty(element.GetString())
            ? element.GetString()
            : null;

    private static string SecretKeyFor(string serverId) => $"mcp-{serverId}";

    private JsonObject ReadEntry(string? raw, string key)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new JsonObject();
        }

        try
        {
            return JsonNode.Parse(raw) as JsonObject ?? new JsonObject();
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "The stored MCP credential entry for key {SecretKey} is not valid JSON; it will be replaced", key);
            return new JsonObject();
        }
    }

    private async Task<JsonDocument> ReadJsonAsync(string url, CancellationToken ct)
    {
        using HttpResponseMessage response = await _metadataClient.GetAsync(url, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        string content = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return JsonDocument.Parse(content);
    }
}

/// <summary>The authorization status of an MCP server, with credential presence.</summary>
/// <param name="Status">Whether the server holds usable tokens.</param>
/// <param name="HasClientId">True when the secret entry holds a non-empty client id.</param>
/// <param name="HasClientSecret">True when the secret entry holds a non-empty client secret.</param>
internal sealed record McpAuthStatusResponse(McpAuthStatus Status, bool HasClientId, bool HasClientSecret);

/// <summary>The authorization status of an MCP server.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
internal enum McpAuthStatus
{
    /// <summary>No tokens are stored for the server.</summary>
    NotAuthorized,

    /// <summary>Usable tokens are stored for the server.</summary>
    Authorized,

    /// <summary>Tokens are stored but expired, with no usable refresh path.</summary>
    Expired,
}
