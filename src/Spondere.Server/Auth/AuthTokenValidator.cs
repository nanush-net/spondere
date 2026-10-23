using System.Security.Claims;

namespace Spondere.Server.Auth;

/// <summary>Refuses any request that does not carry an auth token this server issued.</summary>
/// <remarks>
/// The server accepts no caller it has not issued a token to, so this runs before every endpoint and no endpoint
/// takes a user identity from the request. A token names its user, and that is the only identity a request has.
/// <para>
/// The three auth routes are exempt by necessity: a caller has no token before it logs in, and the status route is
/// how it learns whether onboarding has happened. They are the only exempt routes, and the default is refusal - a
/// route added later is protected until someone deliberately exempts it.
/// </para>
/// </remarks>
internal sealed class AuthTokenValidator
{
    private const string BearerPrefix = "Bearer ";
    private const string UserIdClaim = "user_id";
    private const string Scheme = "AuthToken";

    private readonly RequestDelegate _next;
    private readonly AuthTokenRegistry _tokens;
    private readonly ILogger<AuthTokenValidator> _logger;

    public AuthTokenValidator(
        RequestDelegate next,
        AuthTokenRegistry tokens,
        ILogger<AuthTokenValidator> logger)
    {
        _next = next;
        _tokens = tokens;
        _logger = logger;
    }

    /// <summary>Validates the request's token and continues, or answers unauthorized.</summary>
    /// <param name="context">The request context.</param>
    public async Task InvokeAsync(HttpContext context)
    {
        if (IsExempt(context.Request.Path))
        {
            await _next(context);
            return;
        }

        string? token = ReadToken(context.Request);
        Guid? userId = token is null ? null : _tokens.Validate(token);

        if (userId is null)
        {
            _logger.LogWarning(
                "Refused {Method} {Path}: {Reason}",
                context.Request.Method,
                context.Request.Path,
                token is null ? "no auth token" : "auth token not recognised");

            await RejectAsync(context);
            return;
        }

        context.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(UserIdClaim, userId.Value.ToString())],
            Scheme));

        await _next(context);
    }

    /// <summary>Reads the authenticated user a request belongs to.</summary>
    /// <remarks>
    /// This is the one place the claim name lives, so an endpoint asks here rather than knowing how the identity
    /// was written.
    /// </remarks>
    /// <param name="context">The request context, after this middleware has run.</param>
    /// <returns>The user id. Never null.</returns>
    /// <exception cref="InvalidOperationException">The request carries no authenticated user.</exception>
    internal static string UserIdOf(HttpContext context)
        => context.User.FindFirst(UserIdClaim)?.Value
            ?? throw new InvalidOperationException("The request carries no authenticated user.");

    private static async Task RejectAsync(HttpContext context)
    {
        // A caller that reaches this without a token needs to be told what to do, not just that it failed. The
        // challenge header names the scheme, and the body names the fix.
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        context.Response.Headers.WWWAuthenticate = "Bearer";

        await context.Response.WriteAsJsonAsync(
            new AuthRefusedBody(
                "This request carries no auth token this server issued. Sign in to obtain one, then send it as "
                + "'Authorization: Bearer <token>'."),
            context.RequestAborted);
    }

    private static bool IsExempt(PathString path)
    {
        // Routing matches a route with or without a trailing slash, so the exemption has to read the path the same
        // way. Comparing the raw path would refuse '/auth/login/' while routing it to the login endpoint.
        string value = path.Value ?? "";

        if (value.Length > 1 && value[^1] == '/')
            value = value[..^1];

        return value.Equals("/auth/onboard", StringComparison.OrdinalIgnoreCase)
            || value.Equals("/auth/login", StringComparison.OrdinalIgnoreCase)
            || value.Equals("/auth/status", StringComparison.OrdinalIgnoreCase)
            || value.Equals("/auth/pair", StringComparison.OrdinalIgnoreCase);
    }

    private static string? ReadToken(HttpRequest request)
    {
        string? header = request.Headers.Authorization;

        if (header is null || !header.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
            return null;

        string token = header[BearerPrefix.Length..].Trim();
        return token.Length == 0 ? null : token;
    }

    /// <summary>The body a refused request receives.</summary>
    /// <param name="Error">What was wrong and how to fix it.</param>
    internal sealed record AuthRefusedBody(string Error);
}
