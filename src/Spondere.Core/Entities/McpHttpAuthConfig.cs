namespace Spondere.Core.Entities;

/// <summary>The auth setup an HTTP MCP server uses.</summary>
/// <remarks>
/// The raw credential JSON lives in the secret store under <see cref="SecretKey"/>; it carries the
/// OAuth client id and secret, and the token cache writes the tokens section back to the same entry.
/// </remarks>
public sealed record McpHttpAuthConfig
{
    /// <summary>The key into the secret store where the raw credential JSON lives.</summary>
    public string SecretKey { get; }

    /// <summary>Creates an HTTP auth configuration.</summary>
    /// <param name="secretKey">The key into the secret store where the raw credential JSON lives.</param>
    public McpHttpAuthConfig(string secretKey)
    {
        SecretKey = secretKey;
    }
}
