using System.Text;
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
        string? raw = await _secretService.GetAsync(ComponentScope.Client, key, ct).ConfigureAwait(false);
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
    /// <remarks>Discovers the provider's endpoints via the server's protected-resource metadata, persists them, then challenges with the MCP OAuth scheme. When no client id is stored, registers dynamically via the authorization server's registration endpoint when one is advertised.</remarks>
    public async Task TriggerAuthAsync(string serverId, HttpContext httpContext, CancellationToken ct)
    {
        string key = SecretKeyFor(serverId);
        string? raw = await _secretService.GetAsync(ComponentScope.Client, key, ct).ConfigureAwait(false);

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
            prmUrl = BuildWellKnownUrl(serverUrl, ".well-known/oauth-protected-resource");
        }

        EnsureSecureEndpoint(prmUrl, "protected resource metadata URL");

        JsonDocument prmDocument;
        try
        {
            prmDocument = await ReadJsonAsync(prmUrl, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            // The path-inserted well-known URL failed. Try the root well-known.
            Uri serverUri = new(serverUrl);
            string rootPrmUrl = $"{serverUri.Scheme}://{serverUri.Authority}/.well-known/oauth-protected-resource";

            if (prmUrl == rootPrmUrl)
            {
                // Already tried root - nothing left to try.
                throw;
            }

            EnsureSecureEndpoint(rootPrmUrl, "protected resource metadata URL");
            prmUrl = rootPrmUrl;
            prmDocument = await ReadJsonAsync(prmUrl, ct).ConfigureAwait(false);
        }

        using (prmDocument)
        {
        // RFC 9728 Section 3.3: the PRM document identifies the resource it protects.
        // A tampered PRM could claim to protect a different resource; fail closed.
        if (!prmDocument.RootElement.TryGetProperty("resource", out JsonElement resourceElement)
            || resourceElement.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(resourceElement.GetString()))
        {
            throw new InvalidOperationException("The protected resource metadata is missing the required 'resource' field.");
        }

        string prmResource = resourceElement.GetString()!.TrimEnd('/');
        string expectedResource = serverUrl.TrimEnd('/');
        if (!string.Equals(prmResource, expectedResource, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"The protected resource metadata resource '{prmResource}' does not match the MCP server URL '{serverUrl}'.");
        }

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

        EnsureSecureEndpoint(authServerUri, "authorization server URL");

        string asMetadataUrl = BuildWellKnownUrl(authServerUri, ".well-known/oauth-authorization-server");
        JsonDocument asDocument;
        try
        {
            asDocument = await ReadJsonAsync(asMetadataUrl, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException)
        {
            // Some providers publish metadata only at the OIDC discovery path.
            string oidcUrl = BuildWellKnownUrl(authServerUri, ".well-known/openid-configuration");
            try
            {
                asDocument = await ReadJsonAsync(oidcUrl, ct).ConfigureAwait(false);
            }
            catch (HttpRequestException)
            {
                throw new InvalidOperationException(
                    $"The authorization server metadata could not be fetched from either '{asMetadataUrl}' or '{oidcUrl}'.");
            }
        }

        using (asDocument)
        {
        JsonElement asRoot = asDocument.RootElement;

        // RFC 8414 Section 3.1: the issuer in the metadata MUST match the URL it
        // was fetched from. This prevents metadata spoofing, where a tampered
        // response points the client at attacker-controlled endpoints.
        if (!asRoot.TryGetProperty("issuer", out JsonElement issuerElement)
            || issuerElement.ValueKind != JsonValueKind.String
            || string.IsNullOrWhiteSpace(issuerElement.GetString()))
        {
            throw new InvalidOperationException("The authorization server metadata is missing the required issuer field.");
        }

        // Trailing slashes are not significant here - the authorization server URI
        // is trimmed above, and providers such as Tavily publish the issuer with a
        // trailing slash.
        string issuerValue = issuerElement.GetString()!.TrimEnd('/');
        if (!string.Equals(issuerValue, authServerUri, StringComparison.Ordinal))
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

        // MCP spec scope selection: WWW-Authenticate scope, else PRM scopes_supported, else omit.
        // The AS scopes_supported list is not a valid source for MCP resource scopes.
        List<string> scopes = !string.IsNullOrWhiteSpace(wwwAuthenticateScope)
            ? SplitScopes(wwwAuthenticateScope)
            : prmScopes;

        // If no client id is stored, try dynamic client registration. The
        // authorization server decides whether to issue a confidential client
        // (with a secret) or a public client (PKCE only, no secret).
        if (string.IsNullOrWhiteSpace(clientId))
        {
            if (!asRoot.TryGetProperty("registration_endpoint", out JsonElement regEndpointElement)
                || regEndpointElement.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(regEndpointElement.GetString()))
            {
                throw new InvalidOperationException(
                    $"No OAuth client id stored for MCP server {serverId}, and the authorization server does not support dynamic client registration.");
            }

            string registrationEndpoint = regEndpointElement.GetString()!;
            string redirectUri = $"{httpContext.Request.Scheme}://{httpContext.Request.Host}/signin-mcp";

            DcrClientCredentials dcrCredentials = await RegisterClientAsync(registrationEndpoint, redirectUri, ct).ConfigureAwait(false);
            clientId = dcrCredentials.ClientId;
            clientSecret = dcrCredentials.ClientSecret;

            entry["clientId"] = clientId;
            if (clientSecret is not null)
            {
                entry["clientSecret"] = clientSecret;
                if (dcrCredentials.ClientSecretExpiresAt is not null)
                {
                    entry["clientSecretExpiresAt"] = dcrCredentials.ClientSecretExpiresAt;
                }
            }
            else
            {
                // The server issued a public client - drop any stale secret material.
                entry.Remove("clientSecret");
                entry.Remove("clientSecretExpiresAt");
            }
        }

        entry["tokenEndpoint"] = tokenEndpoint;
        entry["authorizationEndpoint"] = authorizationEndpoint;
        entry["resourceUrl"] = serverUrl;
        entry["scopes"] = new JsonArray(scopes.Select(s => (JsonNode)JsonValue.Create(s)!).ToArray());

        await _secretService.SetAsync(ComponentScope.Client, key, entry.ToJsonString(), ct).ConfigureAwait(false);

        AuthenticationProperties properties = new()
        {
            RedirectUri = $"/auth/mcp/complete?serverId={serverId}",
        };
        properties.Items["serverId"] = serverId;
        properties.Items["clientId"] = clientId;
        if (clientSecret is not null)
        {
            properties.Items["clientSecret"] = clientSecret;
        }
        properties.Items["authEndpoint"] = authorizationEndpoint;
        properties.Items["tokenEndpoint"] = tokenEndpoint;
        properties.Items["scopes"] = string.Join(" ", scopes);
        properties.Items["accessType"] = "offline";
        properties.Items["prompt"] = "consent";
        properties.Items["resourceUrl"] = serverUrl;

        await httpContext.ChallengeAsync("McpOAuth", properties).ConfigureAwait(false);
        }
        }
    }

    /// <summary>Persists the tokens from a completed authorization into the server's secret entry.</summary>
    /// <param name="serverId">The id of the MCP server the tokens belong to.</param>
    /// <param name="tokenResponse">The token response from the provider.</param>
    /// <param name="ct">Cancels the write.</param>
    public async Task PersistTokensAsync(string serverId, OAuthTokenResponse tokenResponse, CancellationToken ct)
    {
        string key = SecretKeyFor(serverId);
        string? raw = await _secretService.GetAsync(ComponentScope.Client, key, ct).ConfigureAwait(false);
        JsonObject entry = ReadEntry(raw, key);

        // Google issues a refresh token only on the first consent. On re-authorization
        // the response carries no refresh_token, so keep the stored one rather than
        // dropping the refresh path.
        string? existingRefreshToken = null;
        if (entry["tokens"] is JsonObject existingTokens)
        {
            existingRefreshToken = existingTokens["refreshToken"]?.GetValue<string>();
        }

        DateTimeOffset expiresAt = tokenResponse.ExpiresIn is not null
            && int.TryParse(tokenResponse.ExpiresIn, out int expiresInSeconds)
                ? DateTimeOffset.UtcNow.AddSeconds(expiresInSeconds)
                : DateTimeOffset.UtcNow.AddHours(1);

        entry["tokens"] = new JsonObject
        {
            ["accessToken"] = tokenResponse.AccessToken,
            ["refreshToken"] = string.IsNullOrEmpty(tokenResponse.RefreshToken) ? existingRefreshToken : tokenResponse.RefreshToken,
            ["expiresAt"] = expiresAt.ToString("O"),
        };

        await _secretService.SetAsync(ComponentScope.Client, key, entry.ToJsonString(), ct).ConfigureAwait(false);
    }

    /// <summary>Removes the stored tokens for the server, keeping its credentials and endpoints.</summary>
    /// <param name="serverId">The id of the MCP server to log out.</param>
    /// <param name="ct">Cancels the write.</param>
    public async Task LogoutAsync(string serverId, CancellationToken ct)
    {
        string key = SecretKeyFor(serverId);
        string? raw = await _secretService.GetAsync(ComponentScope.Client, key, ct).ConfigureAwait(false);
        JsonObject entry = ReadEntry(raw, key);

        entry.Remove("tokens");

        await _secretService.SetAsync(ComponentScope.Client, key, entry.ToJsonString(), ct).ConfigureAwait(false);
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

    private static string BuildWellKnownUrl(string issuer, string wellKnownSuffix)
    {
        Uri uri = new(issuer);
        string path = uri.AbsolutePath.TrimEnd('/');
        return string.IsNullOrEmpty(path)
            ? $"{uri.Scheme}://{uri.Authority}/{wellKnownSuffix}"
            : $"{uri.Scheme}://{uri.Authority}/{wellKnownSuffix}{path}";
    }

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

    /// <summary>Registers this client dynamically with the authorization server (RFC 7591) and returns the issued credentials.</summary>
    /// <param name="registrationEndpoint">The registration endpoint advertised in the authorization server metadata.</param>
    /// <param name="redirectUri">The redirect URI to register for the authorization code flow.</param>
    /// <param name="ct">Cancels the registration request.</param>
    /// <returns>The issued client credentials. The secret is null for public clients, which authenticate with PKCE alone.</returns>
    /// <exception cref="InvalidOperationException">Thrown when registration fails or the response is missing the client id.</exception>
    private async Task<DcrClientCredentials> RegisterClientAsync(
        string registrationEndpoint,
        string redirectUri,
        CancellationToken ct)
    {
        EnsureSecureEndpoint(registrationEndpoint, "dynamic client registration endpoint");

        string requestBody = new JsonObject
        {
            ["redirect_uris"] = new JsonArray(redirectUri),
            ["client_name"] = "Spondere",
            ["grant_types"] = new JsonArray("authorization_code", "refresh_token"),
            ["response_types"] = new JsonArray("code"),
            ["token_endpoint_auth_method"] = "client_secret_post",
        }.ToJsonString();

        using JsonDocument response = await PostJsonAsync(registrationEndpoint, requestBody, ct).ConfigureAwait(false);
        JsonElement root = response.RootElement;

        string? clientId = root.TryGetProperty("client_id", out JsonElement clientIdElement)
            && clientIdElement.ValueKind == JsonValueKind.String
            ? clientIdElement.GetString()
            : null;
        if (string.IsNullOrWhiteSpace(clientId))
        {
            throw new InvalidOperationException("Registration response missing client_id.");
        }

        // A missing client_secret is not an error: the server may issue a public
        // client, in which case the flow proceeds with PKCE alone.
        string? clientSecret = root.TryGetProperty("client_secret", out JsonElement clientSecretElement)
            && clientSecretElement.ValueKind == JsonValueKind.String
            && !string.IsNullOrEmpty(clientSecretElement.GetString())
            ? clientSecretElement.GetString()
            : null;

        long? clientSecretExpiresAt = root.TryGetProperty("client_secret_expires_at", out JsonElement expiresElement)
            && expiresElement.ValueKind == JsonValueKind.Number
            && expiresElement.TryGetInt64(out long parsedExpiresAt)
                ? parsedExpiresAt
                : null;

        return new DcrClientCredentials(clientId, clientSecret, clientSecretExpiresAt);
    }

    private async Task<JsonDocument> ReadJsonAsync(string url, CancellationToken ct)
    {
        using HttpResponseMessage response = await _metadataClient.GetAsync(url, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        string content = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return JsonDocument.Parse(content);
    }

    private async Task<JsonDocument> PostJsonAsync(string url, string jsonBody, CancellationToken ct)
    {
        using StringContent content = new(jsonBody, Encoding.UTF8, "application/json");
        using HttpResponseMessage response = await _metadataClient.PostAsync(url, content, ct).ConfigureAwait(false);
        string responseBody = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            // Try to parse RFC 7591 error response
            string errorDetail = responseBody;
            try
            {
                using JsonDocument errorDoc = JsonDocument.Parse(responseBody);
                if (errorDoc.RootElement.TryGetProperty("error", out JsonElement errorElement))
                {
                    string? error = errorElement.GetString();
                    string? description = errorDoc.RootElement.TryGetProperty("error_description", out JsonElement descElement)
                        ? descElement.GetString()
                        : null;
                    errorDetail = description is not null ? $"{error}: {description}" : error ?? responseBody;
                }
            }
            catch (JsonException) { /* Not JSON, use raw body */ }

            throw new InvalidOperationException(
                $"Dynamic client registration failed with status {(int)response.StatusCode}: {errorDetail}");
        }

        return JsonDocument.Parse(responseBody);
    }
}

/// <summary>The credentials issued by a dynamic client registration (RFC 7591).</summary>
/// <param name="ClientId">The issued client id.</param>
/// <param name="ClientSecret">The issued client secret, or null when the server issues a public client (PKCE only).</param>
/// <param name="ClientSecretExpiresAt">The client secret expiry as a Unix timestamp in seconds, or null when not issued. 0 means never expires.</param>
internal sealed record DcrClientCredentials(
    string ClientId,
    string? ClientSecret,
    long? ClientSecretExpiresAt);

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
