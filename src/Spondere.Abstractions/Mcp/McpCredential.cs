namespace Spondere.Abstractions.Mcp;

/// <summary>A provider credential in the standard shape the MCP client dispatches with.</summary>
/// <remarks>
/// Plugin-facing type: built with object initializers. The parser fills what is relevant for its
/// credential format; a format may carry only a subset of the fields. A bearer-token-only credential
/// carries <see cref="AccessToken"/> and nothing else.
/// </remarks>
public sealed record McpCredential
{
    /// <summary>The access token, when the user already obtained one.</summary>
    /// <value>Null when the credential carries no access token yet.</value>
    public string? AccessToken { get; init; }

    /// <summary>The refresh token used to obtain a new access token.</summary>
    /// <value>Null when the credential carries no refresh token.</value>
    public string? RefreshToken { get; init; }

    /// <summary>The OAuth2 client id.</summary>
    /// <value>Null when the credential format carries no client id.</value>
    public string? ClientId { get; init; }

    /// <summary>The OAuth2 client secret.</summary>
    /// <value>Null when the credential format carries no client secret.</value>
    public string? ClientSecret { get; init; }

    /// <summary>The token endpoint the client uses to refresh the access token.</summary>
    /// <value>Null when the credential format carries no token endpoint.</value>
    public string? TokenUri { get; init; }

    /// <summary>The authorization endpoint used to obtain user consent.</summary>
    /// <value>Null when the credential carries no authorization endpoint.</value>
    public string? AuthUri { get; init; }

    /// <summary>The scopes requested for the credential.</summary>
    /// <value>Null when the credential carries no scope list.</value>
    public IReadOnlyList<string>? Scopes { get; init; }

    /// <summary>The redirect URI registered for the OAuth2 client.</summary>
    /// <value>Null when the credential carries no redirect URI.</value>
    public string? RedirectUri { get; init; }

    /// <summary>The time the access token expires.</summary>
    /// <value>Null when the credential carries no expiry.</value>
    public DateTimeOffset? ExpiresAt { get; init; }
}
