using Spondere.Client.Auth;
using Spondere.Client.Configuration;
using Spondere.Core.Crypto;

namespace Spondere.Client.Endpoints;

/// <summary>The client's auth endpoints, which the browser calls before it has a session.</summary>
/// <remarks>
/// These are the bootstrap surface: the browser cannot open a hub before it holds a session token, so these
/// routes are plain HTTP rather than hub methods. They are mapped before the single-page fallback, otherwise an
/// unmapped auth request would be answered with the app shell.
/// <para>
/// The session token crosses back to the browser, and the client's version beside it in the status response. The
/// server token and the user id stay in this process.
/// </para>
/// <para>
/// A sign-in does one thing here: it produces a session. What follows from being signed in is the concern of
/// whoever subscribes to the session, not of the request that started it.
/// </para>
/// </remarks>
internal static class AuthEndpoints
{
    /// <summary>Maps the client's auth endpoints.</summary>
    /// <param name="app">The application to map onto.</param>
    internal static void MapClientAuthEndpoints(this WebApplication app)
    {
        // Reports what the browser needs in one call: whether the installation has an account, whether the token
        // this browser is holding still works, and which build of the client it is talking to. A token outlives
        // the page but not the client process, so a refresh cannot assume the stored token is live; the version
        // rides along because this is the one call the page makes on every load.
        app.MapGet("/auth/status", async (HttpContext context, AuthService auth, CancellationToken ct) =>
        {
            bool sessionValid = context.User.Identity?.IsAuthenticated == true;

            // The role is only meaningful while the session is live; a closed session reports none.
            string? role = sessionValid ? auth.GetRole() : null;

            return Results.Json(new AuthStatusBody(
                await auth.IsOnboardedAsync(ct),
                sessionValid,
                ClientAppInfo.AppVersion,
                role));
        });

        app.MapPost("/auth/onboard", async (OnboardBody body, AuthService auth, CancellationToken ct) =>
            ToResponse(await auth.OnboardAsync(body.Username, body.Email, body.Password, ct)));

        app.MapPost("/auth/login", async (LoginBody body, AuthService auth, CancellationToken ct) =>
            ToResponse(await auth.LoginAsync(body.Email, body.Password, ct)));

        // The browser pairs, not the client: the token is pasted by the user into this UI, and the trust it
        // establishes belongs to this machine. The browser reaches this route unauthenticated because pairing is
        // what happens before there is anything to authenticate with.
        app.MapPost("/auth/pair", async (PairBody body, PairingClient pairing, CancellationToken ct) =>
        {
            PairingResult result = await pairing.PairAsync(body.PairingToken, ct);

            if (result.Paired)
                return Results.Json(new PairedBody(result.ServerUrl!));

            return Results.Json(new PairRefusedBody(Describe(result.Failure!.Value)));
        });

        // Whether this client still needs pairing. The gate asks before it shows a sign-in form, because a
        // sign-in against an untrusted server cannot succeed.
        app.MapGet("/auth/pair/status", (CertificatePin pin) =>
            Results.Json(new PairStatusBody(pin.IsPinned)));
    }

    private static string Describe(PairingFailure failure) => failure switch
    {
        PairingFailure.MalformedToken =>
            "That is not a pairing token. Paste the whole string the admin gave you, starting with spondere://pair.",
        PairingFailure.TokenRefused =>
            "The server refused that token. It may have expired or already been used - ask the admin for a new one.",
        PairingFailure.CertificateMismatch =>
            "The server's certificate does not match the one the token names. Nothing was sent. Do not retry until "
            + "you have confirmed with the admin that the server was not reinstalled or replaced.",
        _ => "Pairing failed."
    };

    private static IResult ToResponse(SignInResult result)
    {
        if (result.Succeeded)
            return Results.Json(new SessionBody(result.SessionToken!));

        return result.Failure == AuthFailure.Throttled
            ? Results.StatusCode(StatusCodes.Status429TooManyRequests)
            : Results.Unauthorized();
    }

    /// <summary>Request body for onboarding.</summary>
    private sealed record OnboardBody(string Username, string Email, string Password);

    /// <summary>Request body for login.</summary>
    private sealed record LoginBody(string Email, string Password);

    /// <summary>Response body reporting whether onboarding has happened, whether the caller's session is live, the client's version, and the caller's role when signed in.</summary>
    private sealed record AuthStatusBody(bool Onboarded, bool SessionValid, string AppVersion, string? Role);

    /// <summary>Response body carrying the browser's session token.</summary>
    private sealed record SessionBody(string SessionToken);

    /// <summary>Request body carrying the pairing token the admin supplied.</summary>
    private sealed record PairBody(string PairingToken);

    /// <summary>Response body reporting that this client is now paired, and with what.</summary>
    private sealed record PairedBody(string ServerUrl);

    /// <summary>Response body reporting whether this client is paired.</summary>
    private sealed record PairStatusBody(bool Paired);

    /// <summary>Response body reporting why pairing failed.</summary>
    private sealed record PairRefusedBody(string Error);
}
