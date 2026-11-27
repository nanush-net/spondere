using Spondere.Abstractions.Mcp;

namespace Spondere.Tools.Mcp;

/// <summary>Parses Google's OAuth2 client credential JSON into the standard credential shape.</summary>
/// <remarks>
/// Reads Google's MCP OAuth config shape: <c>{"oauth": {"clientId": "...", "clientSecret": "..."}}</c>.
/// </remarks>
public sealed class GoogleOAuthCredentialParser : IMcpCredentialParser
{
    /// <summary>The identifier this parser is selected by.</summary>
    public string ParserId => "google-oauth2";

    /// <inheritdoc />
    public McpCredential Parse(string rawJson)
    {
        // placeholder
        throw new NotImplementedException();
    }
}
