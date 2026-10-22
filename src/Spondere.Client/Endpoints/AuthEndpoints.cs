using Spondere.Client.Auth;

namespace Spondere.Client.Endpoints;


/// <summary>The client's auth endpoints, which the browser calls before it has a session.</summary>
/// <remarks>
/// These are the bootstrap surface: the browser cannot open a hub before it holds a session token, so these three
/// routes are plain HTTP rather than hub methods. They are mapped before the single-page fallback, otherwise an
/// unmapped auth request would be answered with the app shell.
/// <para>
/// Only the session token crosses back to the browser. The server token and the user id stay in this process.
/// </para>
/// </remarks>
internal static class AuthEndpoints
{
    /// <summary>Maps the client's auth endpoints.</summary>
    /// <param name="app">The application to map onto.</param>
    internal static void MapClientAuthEndpoints(this WebApplication app)
    {
        // Reports both facts the gate needs in one call: whether the installation has an account, and whether
        // the token this browser is holding still works. A token outlives the page but not the client process,
        // so a refresh cannot assume the stored token is live.
        app.MapGet("/auth/status", async (
            HttpContext context,
            AuthService auth,
            SessionTokenProvider sessionTokens,
            CancellationToken ct) =>
        {
            string authorization = context.Request.Headers.Authorization.ToString();
            string? token = authorization.StartsWith("Bearer ", StringComparison.Ordinal)
                ? authorization["Bearer ".Length..].Trim()
                : null;

            bool sessionValid = token is not null && sessionTokens.ValidateToken(token) is not null;

            return Results.Json(new AuthStatusBody(await auth.IsOnboardedAsync(ct), sessionValid));
        });

        app.MapPost("/auth/onboard", async (OnboardBody body, AuthService auth, CancellationToken ct) =>
        {
            SignInResult result = await auth.OnboardAsync(body.Username, body.Email, body.Password, ct);
            return ToResponse(result);
        });

        app.MapPost("/auth/login", async (LoginBody body, AuthService auth, CancellationToken ct) =>
        {
            SignInResult result = await auth.LoginAsync(body.Email, body.Password, ct);
            return ToResponse(result);
        });
    }

    private static IResult ToResponse(SignInResult result)
    {
        if (result.Succeeded)
            return Results.Json(new SessionBody(result.SessionToken!));

        return result.Failure == AuthFailure.Throttled
            ? Results.StatusCode(StatusCodes.Status429TooManyRequests)
            : Results.Unauthorized();
    }

    /// <summary>Request body for onboarding.</summary>
    internal sealed record OnboardBody(string Username, string Email, string Password);

    /// <summary>Request body for login.</summary>
    internal sealed record LoginBody(string Email, string Password);

    /// <summary>Response body reporting whether onboarding has happened and whether the caller's session is live.</summary>
    internal sealed record AuthStatusBody(bool Onboarded, bool SessionValid);

    /// <summary>Response body carrying the browser's session token.</summary>
    internal sealed record SessionBody(string SessionToken);
}
