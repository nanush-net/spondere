using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core.Crypto;

namespace Spondere.Server.Auth;

/// <summary>The admin-only routes: user management, sessions, and pairing tokens.</summary>
/// <remarks>
/// Every route here requires the caller to hold the admin role. The role is read from the user record, not from
/// the token, so a demotion takes effect on the next request. A caller that is not an admin is refused with
/// 403; a caller whose token does not resolve is refused earlier by the auth middleware with 401.
/// </remarks>
internal static class AdminEndpoints
{
    private const int MinimumPasswordLength = 4;

    /// <summary>Maps the admin endpoints.</summary>
    /// <remarks>
    /// Removing a user archives their directory, revokes their tokens, then deletes the record. All three steps
    /// happen inside the store's write gate, so a concurrent reader never sees a half-removed user.
    /// </remarks>
    /// <param name="app">The application to map onto.</param>
    /// <param name="users">The user records.</param>
    /// <param name="tokens">The auth token registry.</param>
    /// <param name="pairingTokens">The pairing token store.</param>
    /// <param name="serverCertificate">The certificate this server presents, whose fingerprint an issued pairing token carries.</param>
    /// <param name="pairingAddresses">The host and port of every address the server is configured to listen on, normalized by <see cref="NormalizeAddresses"/>.</param>
    /// <param name="logger">The logger for admin lifecycle events.</param>
    internal static void MapAdminEndpoints(
        this WebApplication app,
        UserStore users,
        AuthTokenRegistry tokens,
        PairingTokenStore pairingTokens,
        X509Certificate2 serverCertificate,
        IReadOnlyList<string> pairingAddresses,
        ILogger logger)
    {
        app.MapPost("/admin/users", (CreateUserBody body, HttpContext context, CancellationToken ct) =>
            CreateUser(body, context, users, logger, ct));

        app.MapGet("/admin/users", (Delegate)((HttpContext context) =>
            ListUsers(context, users)));

        app.MapDelete("/admin/users/{userId:guid}", (Guid userId, HttpContext context, CancellationToken ct) =>
            RemoveUser(userId, context, users, tokens, logger, ct));

        app.MapGet("/admin/sessions", (Guid? userId, HttpContext context) =>
            ListSessions(userId, context, users, tokens));

        app.MapDelete("/admin/sessions", (string id, HttpContext context, CancellationToken ct) =>
            RevokeSession(id, context, users, tokens, logger, ct));

        app.MapGet("/admin/pairing-addresses", (Delegate)((HttpContext context) =>
            ListPairingAddresses(context, users, pairingAddresses)));

        app.MapPost("/admin/pairing-tokens", (HttpContext context, CancellationToken ct) =>
            IssuePairingToken(context, users, pairingTokens, serverCertificate, pairingAddresses, logger, ct));

        app.MapGet("/admin/pairing-tokens", (Delegate)((HttpContext context) =>
            ListPairingTokens(context, users, pairingTokens)));

        app.MapDelete("/admin/pairing-tokens/{id}", (string id, HttpContext context, CancellationToken ct) =>
            RevokePairingToken(id, context, users, pairingTokens, logger, ct));
    }

    /// <summary>Creates a user. Refuses a non-admin caller with 403.</summary>
    private static async Task<IResult> CreateUser(
        CreateUserBody body,
        HttpContext context,
        UserStore users,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        UserRecord? admin = CheckCallerIsAdmin(users, context);
        if (admin is null)
            return Refused("Only an admin can create users.", StatusCodes.Status403Forbidden);

        if (body is null
            || string.IsNullOrWhiteSpace(body.Username)
            || string.IsNullOrWhiteSpace(body.Email)
            || string.IsNullOrEmpty(body.Password)
            || string.IsNullOrWhiteSpace(body.Role))
            return Refused("Username, email, password, and role are all required.", StatusCodes.Status400BadRequest);

        if (body.Password.Length < MinimumPasswordLength)
            return Refused($"The password must be at least {MinimumPasswordLength} characters.", StatusCodes.Status400BadRequest);

        string role = body.Role.Trim().ToLowerInvariant();
        if (role != UserRoles.Admin && role != UserRoles.User)
            return Refused("The role must be 'admin' or 'user'.", StatusCodes.Status400BadRequest);

        PasswordHashResult derivation = PasswordHasher.Hash(body.Password);
        try
        {
            UserRecord user;
            try
            {
                user = await users.CreateAsync(
                    body.Username.Trim(),
                    body.Email.Trim(),
                    derivation.HashString,
                    role,
                    cancellationToken);
            }
            catch (InvalidOperationException)
            {
                return Refused("A user with that email already exists.", StatusCodes.Status409Conflict);
            }

            logger.LogInformation("Admin {AdminId} created user {UserId} with role {Role}", admin.UserId, user.UserId, user.Role);

            return Results.Json(
                new UserSummary(user.UserId, user.Username, user.Email, user.Role, user.CreatedAt),
                statusCode: StatusCodes.Status201Created);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(derivation.EncryptionKey);
        }
    }

    /// <summary>Lists the users without their verifiers. Refuses a non-admin caller with 403.</summary>
    private static async Task<IResult> ListUsers(HttpContext context, UserStore users)
    {
        if (CheckCallerIsAdmin(users, context) is null)
            return Refused("Only an admin can list users.", StatusCodes.Status403Forbidden);

        return Results.Json(await users.ListAsync());
    }

    /// <summary>Removes a user: archives the user's directory, revokes the user's tokens, deletes the record.</summary>
    /// <remarks>
    /// Self-removal and last-admin removal are refused inside the store's write gate before any side effect
    /// happens, so a refused removal changes nothing. If the token revocation fails, the record is left in place
    /// and retrying the removal converges: the archive is skipped and the revocation is retried.
    /// </remarks>
    private static async Task<IResult> RemoveUser(
        Guid userId,
        HttpContext context,
        UserStore users,
        AuthTokenRegistry tokens,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        UserRecord? admin = CheckCallerIsAdmin(users, context);
        if (admin is null)
            return Refused("Only an admin can remove users.", StatusCodes.Status403Forbidden);

        UserRemovalResult result = await users.RemoveAsync(
            userId,
            admin.UserId,
            (target, token) => tokens.RevokeUserAsync(target, token),
            cancellationToken);

        switch (result)
        {
            case UserRemovalResult.Removed:
                logger.LogInformation("Admin {AdminId} removed user {UserId}", admin.UserId, userId);
                return Results.NoContent();
            case UserRemovalResult.NotFound:
                return Refused("No user with that id exists.", StatusCodes.Status404NotFound);
            case UserRemovalResult.SelfRemovalRefused:
                return Refused("You cannot remove your own account.", StatusCodes.Status409Conflict);
            case UserRemovalResult.LastAdminRefused:
                return Refused("The last admin cannot be removed.", StatusCodes.Status409Conflict);
            default:
                throw new InvalidOperationException($"Unknown removal result '{result}'.");
        }
    }

    /// <summary>Lists issued sessions, optionally filtered by user. Refuses a non-admin caller with 403.</summary>
    /// <param name="userId">When set, only sessions issued to this user are listed.</param>
    private static async Task<IResult> ListSessions(
        Guid? userId,
        HttpContext context,
        UserStore users,
        AuthTokenRegistry tokens)
    {
        if (CheckCallerIsAdmin(users, context) is null)
            return Refused("Only an admin can list sessions.", StatusCodes.Status403Forbidden);

        IReadOnlyList<AuthTokenSummary> sessions = await tokens.ListAsync();

        if (userId.HasValue)
            sessions = sessions.Where(session => session.UserId == userId.Value).ToList();

        return Results.Json(sessions);
    }

    /// <summary>Revokes one session by its listed id. Refuses a non-admin caller with 403.</summary>
    /// <param name="id">The session id from the listing.</param>
    private static async Task<IResult> RevokeSession(
        string id,
        HttpContext context,
        UserStore users,
        AuthTokenRegistry tokens,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        UserRecord? admin = CheckCallerIsAdmin(users, context);
        if (admin is null)
            return Refused("Only an admin can revoke sessions.", StatusCodes.Status403Forbidden);

        bool revoked = await tokens.RevokeByIdAsync(id, cancellationToken);

        if (!revoked)
            return Refused("No session with that id exists.", StatusCodes.Status404NotFound);

        logger.LogInformation("Admin {AdminId} revoked a session", admin.UserId);
        return Results.NoContent();
    }

    /// <summary>Lists the host and port of every address this server is configured to listen on. Refuses a non-admin caller with 403.</summary>
    private static IResult ListPairingAddresses(
        HttpContext context,
        UserStore users,
        IReadOnlyList<string> pairingAddresses)
    {
        if (CheckCallerIsAdmin(users, context) is null)
            return Refused("Only an admin can list the pairing addresses.", StatusCodes.Status403Forbidden);

        return Results.Json(new PairingAddressesBody(pairingAddresses));
    }

    /// <summary>Issues a pairing token for this server. Refuses a non-admin caller with 403.</summary>
    /// <remarks>
    /// The address is optional. When the request carries one, it must name one of the configured listen addresses
    /// after normalization; anything else is refused with 400. When the request carries none, the address falls
    /// back to the one the request arrived on.
    /// </remarks>
    private static async Task<IResult> IssuePairingToken(
        HttpContext context,
        UserStore users,
        PairingTokenStore pairingTokens,
        X509Certificate2 serverCertificate,
        IReadOnlyList<string> pairingAddresses,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        UserRecord? admin = CheckCallerIsAdmin(users, context);
        if (admin is null)
            return Refused("Only an admin can issue pairing tokens.", StatusCodes.Status403Forbidden);

        string raw = await new StreamReader(context.Request.Body).ReadToEndAsync(cancellationToken);

        string? requested = null;
        if (!string.IsNullOrWhiteSpace(raw))
        {
            IssuePairingTokenBody? body;
            try
            {
                body = JsonSerializer.Deserialize<IssuePairingTokenBody>(raw, SpondereJson.Options);
            }
            catch (JsonException)
            {
                return Refused("The request body is not valid JSON.", StatusCodes.Status400BadRequest);
            }

            requested = body?.Address;
            if (string.IsNullOrWhiteSpace(requested))
                return Refused(
                    "The address is required and must be a host and port, such as '192.168.1.10:9192'.",
                    StatusCodes.Status400BadRequest);
        }

        string address;
        if (requested is null)
        {
            address = ServerAddress(context);
        }
        else
        {
            string? normalized = NormalizeAddress(requested);
            if (normalized is null)
                return Refused(
                    "The address is required and must be a host and port, such as '192.168.1.10:9192'.",
                    StatusCodes.Status400BadRequest);

            if (!pairingAddresses.Contains(normalized, StringComparer.OrdinalIgnoreCase))
                return Refused(
                    "The address is not one this server is configured to listen on. Pick one of the listed addresses.",
                    StatusCodes.Status400BadRequest);

            address = normalized;
        }

        (string token, DateTimeOffset expiresAt) = await pairingTokens.IssueAsync(
            address,
            CertificatePin.FingerprintOf(serverCertificate),
            cancellationToken);

        logger.LogInformation("Admin {AdminId} issued a pairing token expiring at {ExpiresAt}", admin.UserId, expiresAt);

        return Results.Json(new PairingTokenIssuedBody(token, expiresAt));
    }

    /// <summary>Normalizes a URL or host and port to <c>host:port</c>.</summary>
    /// <param name="value">The address to normalize, with or without a scheme.</param>
    /// <returns>The <c>host:port</c> form, to be compared case-insensitively, or null when the value cannot be read as an address.</returns>
    internal static string? NormalizeAddress(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        string candidate = value.Contains("://", StringComparison.Ordinal) ? value : "https://" + value.Trim();
        return Uri.TryCreate(candidate, UriKind.Absolute, out Uri? uri) && !string.IsNullOrEmpty(uri.Host)
            ? $"{uri.Host}:{uri.Port}"
            : null;
    }

    /// <summary>Normalizes a configured listen address list.</summary>
    /// <remarks>Entries that cannot be read as a host and port are dropped; a wildcard host is one such entry.</remarks>
    /// <param name="urls">The configured listen addresses, as they appear in the settings.</param>
    /// <returns>The distinct <c>host:port</c> addresses. Never null.</returns>
    internal static IReadOnlyList<string> NormalizeAddresses(IEnumerable<string> urls)
        => urls
            .Select(NormalizeAddress)
            .Where(address => address is not null)
            .Select(address => address!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>Lists the unexpired pairing tokens. Refuses a non-admin caller with 403.</summary>
    private static async Task<IResult> ListPairingTokens(
        HttpContext context,
        UserStore users,
        PairingTokenStore pairingTokens)
    {
        if (CheckCallerIsAdmin(users, context) is null)
            return Refused("Only an admin can list pairing tokens.", StatusCodes.Status403Forbidden);

        return Results.Json(await pairingTokens.ListAsync());
    }

    /// <summary>Revokes a pairing token. Refuses a non-admin caller with 403.</summary>
    /// <remarks>An id that matches no entry, or an expired entry, is a no-op success.</remarks>
    /// <param name="id">The token's own id, as listed.</param>
    private static async Task<IResult> RevokePairingToken(
        string id,
        HttpContext context,
        UserStore users,
        PairingTokenStore pairingTokens,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        UserRecord? admin = CheckCallerIsAdmin(users, context);
        if (admin is null)
            return Refused("Only an admin can revoke pairing tokens.", StatusCodes.Status403Forbidden);

        await pairingTokens.RevokeAsync(id, cancellationToken);

        logger.LogInformation("Admin {AdminId} revoked a pairing token", admin.UserId);
        return Results.NoContent();
    }

    /// <summary>Checks whether the caller is an admin.</summary>
    /// <param name="users">The user records.</param>
    /// <param name="context">The request context, after the auth middleware has run.</param>
    /// <returns>The caller's record when the caller is an admin; null otherwise.</returns>
    private static UserRecord? CheckCallerIsAdmin(UserStore users, HttpContext context)
    {
        Guid userId = Guid.Parse(AuthTokenValidator.UserIdOf(context));
        UserRecord? user = users.FindById(userId);

        return user is not null && string.Equals(user.Role, UserRoles.Admin, StringComparison.OrdinalIgnoreCase)
            ? user
            : null;
    }

    /// <summary>Describes where a client should reach this server.</summary>
    /// <remarks>The host the request arrived on, so the token names an address the client can actually use.</remarks>
    /// <param name="context">The request context.</param>
    /// <returns>The host and port. Never null.</returns>
    private static string ServerAddress(HttpContext context)
    {
        string host = context.Request.Host.Host;

        if (string.IsNullOrEmpty(host))
            host = "localhost";

        return $"{host}:{context.Connection.LocalPort}";
    }

    /// <summary>Builds the refusal body for an admin route.</summary>
    /// <param name="error">What was wrong and what to do about it.</param>
    /// <param name="statusCode">The HTTP status to return.</param>
    /// <returns>A JSON result carrying the refusal.</returns>
    private static IResult Refused(string error, int statusCode)
        => Results.Json(new RefusedBody(error), statusCode: statusCode);

    /// <summary>Request body for creating a user.</summary>
    /// <param name="Username">The display name.</param>
    /// <param name="Email">The login identifier.</param>
    /// <param name="Password">The initial password. The minimum length is enforced here because the admin sets it in the clear.</param>
    /// <param name="Role">The role to assign: <c>admin</c> or <c>user</c>.</param>
    internal sealed record CreateUserBody(string Username, string Email, string Password, string Role);

    /// <summary>Response body carrying a newly issued pairing token.</summary>
    internal sealed record PairingTokenIssuedBody(string Token, DateTimeOffset ExpiresAt);

    /// <summary>Response body listing the addresses an issued pairing token may carry.</summary>
    /// <param name="Addresses">The host and port of every address this server listens on.</param>
    internal sealed record PairingAddressesBody(IReadOnlyList<string> Addresses);

    /// <summary>Request body for issuing a pairing token.</summary>
    /// <param name="Address">The configured address the token should carry. Absent or null to use the address the request arrived on.</param>
    internal sealed record IssuePairingTokenBody(string? Address);
}
