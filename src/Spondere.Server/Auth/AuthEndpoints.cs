using System.Security.Cryptography;
using Spondere.Core.Crypto;
using Spondere.Core.Entities;
using Spondere.Core.Persistence;
using Spondere.Server.Stores;

namespace Spondere.Server.Auth;

/// <summary>The server's auth endpoints: onboarding, login, and onboarding status.</summary>
/// <remarks>
/// These three routes are reachable without a token by necessity - a caller has no token before it logs in. They
/// are the only such routes; every other endpoint requires one.
/// <para>
/// The password crosses this boundary in a request body. It is verified here and never stored: the user record
/// holds the verifier string, from which the password cannot be recovered.
/// </para>
/// </remarks>
internal static class AuthEndpoints
{
    /// <summary>Maps the auth endpoints.</summary>
    /// <param name="app">The application to map onto.</param>
    /// <param name="users">The user records.</param>
    /// <param name="tokens">The auth token registry.</param>
    /// <param name="throttle">The login throttle.</param>
    /// <param name="logger">The logger for auth lifecycle events.</param>
    /// <param name="stores">The store registry, which the default project is created through.</param>
    internal static void MapAuthEndpoints(
        this WebApplication app,
        UserStore users,
        AuthTokenRegistry tokens,
        LoginThrottle throttle,
        StoreRegistry stores,
        ILogger logger)
    {
        app.MapGet("/auth/status", () => Results.Json(new AuthStatusBody(users.HasUsers())));

        app.MapPost("/auth/onboard", async (OnboardBody body, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.Username)
                || string.IsNullOrWhiteSpace(body.Email)
                || string.IsNullOrEmpty(body.Password))
                return Results.BadRequest("Username, email, and password are all required.");

            PasswordHashResult derivation = PasswordHasher.Hash(body.Password);

            try
            {
                UserRecord user = await users.CreateFirstUserAsync(
                    body.Username.Trim(),
                    body.Email.Trim(),
                    derivation.HashString,
                    ct);

                await CreateDefaultProjectAsync(stores, user.UserId.ToString(), ct);

                string authToken = await tokens.IssueAsync(user.UserId, ct);
                logger.LogInformation("Onboarded user {UserId} as {Role}", user.UserId, user.Role);

                return Results.Json(new AuthResultBody(
                    authToken,
                    user.UserId,
                    Convert.ToBase64String(derivation.Salt)));
            }
            catch (InvalidOperationException)
            {
                // A user appeared between the status check and this write. Onboarding is first-wins, so the
                // second caller is refused rather than allowed to add a user.
                return Results.BadRequest("A user already exists. Onboarding creates the first user only.");
            }
            finally
            {
                CryptographicOperations.ZeroMemory(derivation.EncryptionKey);
            }
        });

        app.MapPost("/auth/login", async (LoginBody body, HttpContext context, CancellationToken ct) =>
        {
            string sourceAddress = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

            TimeSpan remaining = throttle.RemainingBackoff(sourceAddress);
            if (remaining > TimeSpan.Zero)
            {
                context.Response.Headers.RetryAfter = ((int)Math.Ceiling(remaining.TotalSeconds)).ToString();
                return Results.StatusCode(StatusCodes.Status429TooManyRequests);
            }

            UserRecord? user = users.FindByEmail(body.Email.Trim());
            byte[]? encryptionKey = user is null ? null : PasswordHasher.Verify(body.Password, user.PasswordHash);

            if (user is null || encryptionKey is null)
            {
                throttle.RecordFailure(sourceAddress);
                return Results.Unauthorized();
            }

            // The server verifies the password; it has no use for the derived key, which unlocks the client's
            // own secret store. It is discarded as soon as the verifier has been checked.
            CryptographicOperations.ZeroMemory(encryptionKey);
            throttle.RecordSuccess(sourceAddress);

            string authToken = await tokens.IssueAsync(user.UserId, ct);

            // The salt travels so the client can derive the same key. It is not a secret - its only job is to
            // make this user's derivation unique - and the key itself never leaves either process.
            return Results.Json(new AuthResultBody(
                authToken,
                user.UserId,
                Convert.ToBase64String(PasswordHasher.ReadSalt(user.PasswordHash))));
        });
    }

    /// <summary>Creates the project a new user starts in.</summary>
    /// <remarks>
    /// An ordinary project: renamable, carrying no directives, no blackboard, and no knowledge base slots. It
    /// exists first, which is the only thing that makes it the default.
    /// </remarks>
    /// <param name="stores">The store registry.</param>
    /// <param name="userId">Id of the user the project belongs to.</param>
    /// <param name="ct">Cancels the write.</param>
    private static async Task CreateDefaultProjectAsync(StoreRegistry stores, string userId, CancellationToken ct)
    {
        Project project = new(
            EntityIds.NewId(),
            "Default Project",
            directives: [],
            blackboardPath: string.Empty,
            knowledgeBaseSlots: []);

        await stores.GetProjectStore(userId).CreateAsync(project, ct);
    }

    /// <summary>Request body for onboarding.</summary>
    internal sealed record OnboardBody(string Username, string Email, string Password);

    /// <summary>Request body for login.</summary>
    internal sealed record LoginBody(string Email, string Password);

    /// <summary>Response body reporting whether onboarding has happened.</summary>
    internal sealed record AuthStatusBody(bool Onboarded);

    /// <summary>Response body carrying a token, the user it authenticates, and the salt its password was derived with.</summary>
    internal sealed record AuthResultBody(string AuthToken, Guid UserId, string Salt);
}
