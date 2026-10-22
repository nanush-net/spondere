using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Spondere.Client.Auth;

/// <summary>Authenticates a browser request by the opaque session token it carries.</summary>
/// <remarks>
/// The token arrives in one of two places. An HTTP request carries it in the <c>Authorization: Bearer</c> header.
/// A SignalR connection carries it in the <c>access_token</c> query parameter, because a WebSocket handshake
/// cannot set request headers - so both are read here, and the query string is the path that matters for hubs.
/// <para>
/// A missing or unknown token is an expected outcome: the request is anonymous and the authorization policy
/// rejects it, which the browser sees as a 401.
/// </para>
/// </remarks>
internal sealed class SessionTokenAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    /// <summary>The scheme name the client's authentication registers.</summary>
    internal const string SchemeName = "SpondereSession";

    private const string AccessTokenQueryKey = "access_token";

    private readonly SessionTokenProvider _sessionTokens;

    public SessionTokenAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        SessionTokenProvider sessionTokens)
        : base(options, logger, encoder)
    {
        _sessionTokens = sessionTokens;
    }

    /// <summary>Reads the session token and authenticates the request from it.</summary>
    /// <returns>The outcome. Never null.</returns>
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string? token = ReadToken();

        if (token is null)
            return Task.FromResult(AuthenticateResult.NoResult());

        Guid? userId = _sessionTokens.ValidateToken(token);

        if (userId is null)
            return Task.FromResult(AuthenticateResult.Fail("The session token is not valid."));

        ClaimsIdentity identity = new(SchemeName, "user_id", "role");
        identity.AddClaim(new Claim("user_id", userId.Value.ToString()));

        ClaimsPrincipal principal = new(identity);
        AuthenticationTicket ticket = new(principal, SchemeName);

        return Task.FromResult(AuthenticateResult.Success(ticket));
    }

    private string? ReadToken()
    {
        string authorization = Request.Headers.Authorization.ToString();

        if (authorization.StartsWith("Bearer ", StringComparison.Ordinal))
            return authorization["Bearer ".Length..].Trim();

        string? accessToken = Request.Query[AccessTokenQueryKey];
        return string.IsNullOrEmpty(accessToken) ? null : accessToken;
    }
}
