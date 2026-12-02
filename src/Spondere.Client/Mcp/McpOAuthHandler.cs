using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Spondere.Client.Mcp;

/// <summary>The OAuth handler for the MCP authorization flow.</summary>
/// <remarks>
/// Reads the per-server provider configuration (endpoints, client id, client secret, scopes) from
/// <see cref="AuthenticationProperties.Items"/> at challenge and token-exchange time, so one handler serves every MCP server.
/// A missing client secret means the server issued a public client; the exchange then relies on PKCE alone.
/// </remarks>
internal sealed class McpOAuthHandler : OAuthHandler<McpOAuthOptions>
{
    /// <summary>Creates the handler with the standard OAuth dependencies.</summary>
    /// <param name="options">The options monitor for the OAuth scheme.</param>
    /// <param name="logger">The logger factory.</param>
    /// <param name="encoder">The URL encoder for building query strings.</param>
    public McpOAuthHandler(IOptionsMonitor<McpOAuthOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    /// <summary>Builds the authorization challenge URL from the provider endpoints carried in the authentication properties.</summary>
    /// <param name="properties">The authentication properties whose items carry the authorization endpoint, client id, and scopes.</param>
    /// <param name="redirectUri">The redirect URI the provider sends the user agent back to.</param>
    /// <returns>The absolute authorization URL to redirect the browser to.</returns>
    /// <remarks>Reads <c>authEndpoint</c>, <c>clientId</c>, and <c>scopes</c> from <paramref name="properties"/>.Items and returns the challenge URL.</remarks>
    protected override string BuildChallengeUrl(AuthenticationProperties properties, string redirectUri)
    {
        string authEndpoint = properties.Items["authEndpoint"]
            ?? throw new InvalidOperationException("The MCP OAuth challenge requires an 'authEndpoint' item in the authentication properties.");
        string clientId = properties.Items["clientId"]
            ?? throw new InvalidOperationException("The MCP OAuth challenge requires a 'clientId' item in the authentication properties.");
        string? scopes = properties.Items["scopes"];

        Dictionary<string, string?> parameters = new()
        {
            ["client_id"] = clientId,
            ["redirect_uri"] = redirectUri,
            ["response_type"] = "code",
            ["scope"] = scopes,
        };

        string? accessType = properties.Items["accessType"];
        if (!string.IsNullOrWhiteSpace(accessType))
        {
            parameters["access_type"] = accessType;
        }

        string? prompt = properties.Items["prompt"];
        if (!string.IsNullOrWhiteSpace(prompt))
        {
            parameters["prompt"] = prompt;
        }

        string? resourceUrl = properties.Items["resourceUrl"];
        if (!string.IsNullOrWhiteSpace(resourceUrl))
        {
            parameters["resource"] = resourceUrl;
        }

        if (Options.UsePkce)
        {
            string codeVerifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            properties.Items[OAuthConstants.CodeVerifierKey] = codeVerifier;
            byte[] challengeBytes = SHA256.HashData(Encoding.UTF8.GetBytes(codeVerifier));
            parameters[OAuthConstants.CodeChallengeKey] = WebEncoders.Base64UrlEncode(challengeBytes);
            parameters[OAuthConstants.CodeChallengeMethodKey] = OAuthConstants.CodeChallengeMethodS256;
        }

        string state = Options.StateDataFormat.Protect(properties);
        parameters["state"] = state;

        return QueryHelpers.AddQueryString(authEndpoint, parameters);
    }

    /// <summary>Exchanges an authorization code for tokens at the provider's token endpoint.</summary>
    /// <param name="context">The code exchange context carrying the code, redirect URI, and the properties with the token endpoint and client credentials.</param>
    /// <returns>The token response from the provider.</returns>
    /// <remarks>Reads <c>tokenEndpoint</c> and <c>clientId</c> from <c>context.Properties.Items</c> and POSTs the code exchange there. <c>clientSecret</c> is sent only when present; a public client authenticates with the PKCE code verifier alone.</remarks>
    protected override async Task<OAuthTokenResponse> ExchangeCodeAsync(OAuthCodeExchangeContext context)
    {
        string tokenEndpoint = context.Properties.Items["tokenEndpoint"]
            ?? throw new InvalidOperationException("The MCP OAuth code exchange requires a 'tokenEndpoint' item in the authentication properties.");
        string clientId = context.Properties.Items["clientId"]
            ?? throw new InvalidOperationException("The MCP OAuth code exchange requires a 'clientId' item in the authentication properties.");
        string? clientSecret = context.Properties.Items.TryGetValue("clientSecret", out string? secret)
            && !string.IsNullOrWhiteSpace(secret)
                ? secret
                : null;

        Dictionary<string, string> parameters = new()
        {
            ["client_id"] = clientId,
            ["redirect_uri"] = context.RedirectUri,
            ["code"] = context.Code,
            ["grant_type"] = "authorization_code",
        };

        if (clientSecret is not null)
        {
            parameters["client_secret"] = clientSecret;
        }

        if (context.Properties.Items.TryGetValue(OAuthConstants.CodeVerifierKey, out string? codeVerifier)
            && !string.IsNullOrEmpty(codeVerifier))
        {
            parameters["code_verifier"] = codeVerifier;
            context.Properties.Items.Remove(OAuthConstants.CodeVerifierKey);
        }

        if (context.Properties.Items.TryGetValue("resourceUrl", out string? resourceUrl)
            && !string.IsNullOrWhiteSpace(resourceUrl))
        {
            parameters["resource"] = resourceUrl;
        }

        HttpRequestMessage request = new(HttpMethod.Post, tokenEndpoint)
        {
            Content = new FormUrlEncodedContent(parameters),
        };

        HttpResponseMessage response = await Options.Backchannel.SendAsync(request, Context.RequestAborted).ConfigureAwait(false);
        string content = await response.Content.ReadAsStringAsync(Context.RequestAborted).ConfigureAwait(false);
        JsonDocument json = JsonDocument.Parse(content);

        return response.IsSuccessStatusCode
            ? OAuthTokenResponse.Success(json)
            : OAuthTokenResponse.Failed(new InvalidOperationException($"The token endpoint returned status {(int)response.StatusCode}: {content}"));
    }
}
