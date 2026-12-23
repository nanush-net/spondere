using System.Security.Cryptography;
using Spondere.Core.Crypto;

namespace Spondere.Server.Auth;

/// <summary>The self-service routes: password change and profile.</summary>
/// <remarks>
/// The caller is always the subject. There is no parameter that names another user, so one user can never act on
/// another through these routes. Authentication is enforced by the auth middleware before this runs.
/// </remarks>
internal static class UserEndpoints
{
    /// <summary>Maps the self-service endpoints.</summary>
    /// <param name="app">The application to map onto.</param>
    /// <param name="users">The user records.</param>
    /// <param name="tokens">The auth token registry.</param>
    /// <param name="throttle">The throttle that slows down repeated password failures per user.</param>
    /// <param name="logger">The logger for self-service lifecycle events.</param>
    internal static void MapUserEndpoints(
        this WebApplication app,
        UserStore users,
        AuthTokenRegistry tokens,
        FailureThrottle throttle,
        ILogger logger)
    {
        app.MapPost("/auth/password", (ChangePasswordBody body, HttpContext context, CancellationToken ct) =>
            ChangePassword(body, context, users, tokens, throttle, logger, ct));

        app.MapPut("/auth/profile", (UpdateProfileBody body, HttpContext context, CancellationToken ct) =>
            UpdateProfile(body, context, users, ct));
    }

    /// <summary>Changes the caller's password.</summary>
    /// <remarks>
    /// The new password never reaches the server. The client sends the current password and the salt and
    /// verifier derived from the new password. The server validates that the verifier is well formed and that
    /// its salt matches the salt that was sent, verifies the current password, revokes the caller's tokens,
    /// swaps the verifier in one atomic write, and issues one fresh token.
    /// <para>
    /// Every failure returns the same status and the same body, and success returns the only other shape the
    /// endpoint produces, so the response tells an attacker nothing about which check failed. A wrong password,
    /// a malformed request, a throttled caller, and a vanished record are indistinguishable from outside. The
    /// throttle key is the caller's user id, so it limits how fast one account can be probed without affecting
    /// anyone else. A throttled call is refused before any derivation runs.
    /// </para>
    /// <para>
    /// Tokens are revoked before the verifier is swapped, so a failure between the two writes leaves the old
    /// password working and no usable stolen session: the failure mode is a logged-out legitimate user, never a
    /// live attacker.
    /// </para>
    /// </remarks>
    private static async Task<IResult> ChangePassword(
        ChangePasswordBody body,
        HttpContext context,
        UserStore users,
        AuthTokenRegistry tokens,
        FailureThrottle throttle,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        Guid userId = Guid.Parse(AuthTokenValidator.UserIdOf(context));
        string throttleKey = $"password:{userId}";

        if (throttle.RemainingBackoff(throttleKey) > TimeSpan.Zero)
            return PasswordChangeRefused();

        if (body is null
            || string.IsNullOrWhiteSpace(body.CurrentPassword)
            || string.IsNullOrWhiteSpace(body.NewSalt)
            || string.IsNullOrWhiteSpace(body.NewVerifier)
            || !PasswordHasher.IsWellFormed(body.NewVerifier)
            || !SaltMatches(body.NewSalt, body.NewVerifier))
        {
            throttle.RecordFailure(throttleKey);
            return PasswordChangeRefused();
        }

        UserRecord? user = users.FindById(userId);

        if (user is null)
        {
            throttle.RecordFailure(throttleKey);
            return PasswordChangeRefused();
        }

        byte[]? encryptionKey = null;
        try
        {
            encryptionKey = PasswordHasher.Verify(body.CurrentPassword, user.PasswordHash);
        }
        catch (FormatException)
        {
            // The stored hash is not parseable. That is a server-side defect, not a caller error; report it and
            // answer with the same failure shape so nothing leaks.
            logger.LogError("User {UserId} holds an unverifiable stored hash; refusing the password change", userId);
        }

        if (encryptionKey is null)
        {
            throttle.RecordFailure(throttleKey);
            return PasswordChangeRefused();
        }

        CryptographicOperations.ZeroMemory(encryptionKey);

        int revoked = await tokens.RevokeUserAsync(userId, cancellationToken);

        bool updated = await users.UpdatePasswordHashAsync(userId, body.NewVerifier, cancellationToken);

        if (!updated)
        {
            logger.LogError("User {UserId} vanished between verification and password swap; tokens were already revoked", userId);
            return PasswordChangeRefused();
        }

        string freshToken = await tokens.IssueAsync(userId, cancellationToken);
        throttle.RecordSuccess(throttleKey);

        logger.LogInformation("Password changed for user {UserId}; {RevokedCount} session(s) revoked", userId, revoked);

        return Results.Json(new PasswordChangedBody(freshToken));
    }

    /// <summary>Checks that a client-supplied verifier carries the salt the client also supplied.</summary>
    /// <remarks>
    /// The verifier string is self-describing, so the check is byte-for-byte: base64-decode both and compare.
    /// A mismatch means the two halves of the request describe different derivations and the verifier must not
    /// be stored.
    /// </remarks>
    private static bool SaltMatches(string newSalt, string verifier)
    {
        byte[]? embeddedSalt = PasswordHasher.TryReadSalt(verifier);
        if (embeddedSalt is null)
            return false;

        try
        {
            byte[] suppliedSalt = Convert.FromBase64String(newSalt);
            return CryptographicOperations.FixedTimeEquals(suppliedSalt, embeddedSalt);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>The single failure shape every failure path of the password change returns.</summary>
    private static IResult PasswordChangeRefused()
        => Results.Json(new RefusedBody("The password change could not be completed."),
            statusCode: StatusCodes.Status403Forbidden);

    /// <summary>Replaces the caller's display name and email.</summary>
    /// <remarks>The email uniqueness check is case-insensitive and runs inside the store's write gate.</remarks>
    private static async Task<IResult> UpdateProfile(
        UpdateProfileBody body,
        HttpContext context,
        UserStore users,
        CancellationToken cancellationToken)
    {
        if (body is null
            || string.IsNullOrWhiteSpace(body.Username)
            || string.IsNullOrWhiteSpace(body.Email))
            return Results.Json(
                new RefusedBody("Username and email are both required."),
                statusCode: StatusCodes.Status400BadRequest);

        Guid userId = Guid.Parse(AuthTokenValidator.UserIdOf(context));

        UserRecord? updated;
        try
        {
            updated = await users.UpdateProfileAsync(userId, body.Username.Trim(), body.Email.Trim(), cancellationToken);
        }
        catch (InvalidOperationException)
        {
            return Results.Json(
                new RefusedBody("That email is already in use by another account."),
                statusCode: StatusCodes.Status409Conflict);
        }

        if (updated is null)
            return Results.Unauthorized();

        return Results.Json(new AuthMeBody(updated.UserId, updated.Username, updated.Email, updated.Role));
    }

    /// <summary>Request body for a password change.</summary>
    /// <param name="CurrentPassword">The caller's current password, verified server-side.</param>
    /// <param name="NewSalt">The salt the client derived the new verifier with.</param>
    /// <param name="NewVerifier">The verifier string of the new password, in the stored format.</param>
    internal sealed record ChangePasswordBody(string CurrentPassword, string NewSalt, string NewVerifier);

    /// <summary>Response body carrying the fresh token issued after a password change.</summary>
    internal sealed record PasswordChangedBody(string AuthToken);

    /// <summary>Request body for a profile update.</summary>
    /// <param name="Username">The new display name.</param>
    /// <param name="Email">The new login identifier.</param>
    internal sealed record UpdateProfileBody(string Username, string Email);
}
