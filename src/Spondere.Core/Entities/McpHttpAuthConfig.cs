namespace Spondere.Core.Entities;

/// <summary>The auth setup an HTTP MCP server uses.</summary>
/// <remarks>
/// The raw credential JSON lives in the secret store under <see cref="SecretKey"/>; the parser named by
/// <see cref="ParserId"/> turns it into the standard credential shape at dispatch time.
/// </remarks>
public sealed record McpHttpAuthConfig
{
    /// <summary>The id of the credential parser that reads this server's raw credential JSON.</summary>
    public string ParserId { get; }

    /// <summary>The key into the secret store where the raw credential JSON lives.</summary>
    public string SecretKey { get; }

    /// <summary>Creates an HTTP auth configuration.</summary>
    /// <param name="parserId">The id of the credential parser that reads the raw credential JSON.</param>
    /// <param name="secretKey">The key into the secret store where the raw credential JSON lives.</param>
    public McpHttpAuthConfig(string parserId, string secretKey)
    {
        ParserId = parserId;
        SecretKey = secretKey;
    }
}
