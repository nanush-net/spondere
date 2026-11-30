using Microsoft.AspNetCore.Authentication.OAuth;

namespace Spondere.Client.Mcp;

/// <summary>OAuth options for the MCP authorization flow.</summary>
/// <remarks>
/// Placeholder client id and secret pass startup validation; the real per-server credentials
/// flow through <c>AuthenticationProperties.Items</c> at challenge time.
/// </remarks>
internal sealed class McpOAuthOptions : OAuthOptions
{
    /// <summary>Creates the options with the MCP callback path and PKCE enabled.</summary>
    public McpOAuthOptions()
    {
        CallbackPath = "/signin-mcp";
        UsePkce = true;
        SaveTokens = false;
        ClientSecret = "placeholder";
        ClientId = "placeholder";
        AuthorizationEndpoint = "https://placeholder/oauth/authorize";
        TokenEndpoint = "https://placeholder/oauth/token";
        ClaimActions.Clear();
    }
}
