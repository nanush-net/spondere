using System.Security.Cryptography.X509Certificates;
using Spondere.Core.Crypto;

namespace Spondere.Server.Auth;

/// <summary>The routes a client uses to establish trust in this server before it has an account.</summary>
/// <remarks>
/// Pairing is the one exchange that happens before any credential exists, so it is exempt from token validation for
/// the same reason login is. It replaces nothing: a paired client still logs in, and pairing grants no session.
/// <para>
/// The token string carries two independent things. The fingerprint lets the client verify that the server it
/// reached is the one the admin named. The secret lets the server verify that the client was authorised. Neither
/// works alone: a fingerprint is public, and a secret over an unauthenticated channel proves nothing.
/// </para>
/// <para>
/// A new token is issued only to an admin. The very first one is printed at startup, because there is no admin yet
/// to ask.
/// </para>
/// </remarks>
internal static class PairingEndpoints
{
    private const string AdminRole = "admin";

    /// <summary>Maps the pairing endpoints.</summary>
    /// <param name="app">The application to map onto.</param>
    /// <param name="tokens">The pairing token store.</param>
    /// <param name="users">The user records, which are the authority for a role.</param>
    /// <param name="serverCertificate">The certificate this server presents, whose fingerprint the token carries.</param>
    internal static void MapPairingEndpoints(
        this WebApplication app,
        PairingTokenStore tokens,
        UserStore users,
        X509Certificate2 serverCertificate)
    {
        // Consuming a token is what authorises enrolment. It is exempt from auth by necessity: the caller has no
        // token yet, and this exchange is what earns the trust needed to ask for one.
        app.MapPost("/auth/pair", async (PairBody body, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.Secret))
                return Results.BadRequest("A pairing secret is required.");

            string? fingerprint = await tokens.ConsumeAsync(body.Secret, ct);

            if (fingerprint is null)
                return Results.Json(
                    new PairRefusedBody("That pairing token is unknown, expired, or already used. Ask the admin for a new one."),
                    statusCode: StatusCodes.Status401Unauthorized);

            return Results.Json(new PairAcceptedBody(fingerprint));
        });

        app.MapPost("/auth/pairing-token", async (HttpContext context, CancellationToken ct) =>
        {
            Guid userId = Guid.Parse(AuthTokenValidator.UserIdOf(context));
            UserRecord? user = users.FindById(userId);

            if (user is null || user.Role != AdminRole)
                return Results.Json(
                    new PairRefusedBody("Only an admin can issue a pairing token."),
                    statusCode: StatusCodes.Status403Forbidden);

            (string token, DateTimeOffset expiresAt) = await tokens.IssueAsync(
                AddressOf(context),
                CertificatePin.FingerprintOf(serverCertificate),
                ct);

            return Results.Json(new PairingTokenBody(token, expiresAt));
        });
    }

    /// <summary>Describes where a client should reach this server.</summary>
    /// <remarks>The host the request arrived on, so the token names an address the client can actually use.</remarks>
    /// <param name="context">The request context.</param>
    /// <returns>The host and port. Never null.</returns>
    private static string AddressOf(HttpContext context)
    {
        string host = context.Request.Host.Host;

        if (string.IsNullOrEmpty(host))
            host = "localhost";

        return $"{host}:{context.Connection.LocalPort}";
    }

    /// <summary>Request body carrying a pairing secret.</summary>
    internal sealed record PairBody(string Secret);

    /// <summary>Response body carrying the fingerprint the client should expect.</summary>
    internal sealed record PairAcceptedBody(string Fingerprint);

    /// <summary>Response body carrying a newly issued pairing token.</summary>
    internal sealed record PairingTokenBody(string Token, DateTimeOffset ExpiresAt);

    /// <summary>Response body reporting why pairing was refused.</summary>
    internal sealed record PairRefusedBody(string Error);
}
