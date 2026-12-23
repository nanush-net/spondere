using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Client.Server;
using Spondere.Core.Crypto;
using Spondere.Core.Persistence;

namespace Spondere.Client.Auth;

/// <summary>Holds the signed-in user's key material and answers the questions the rest of the client asks.</summary>
/// <remarks>
/// The password is the single input. One derivation gives the key that unseals this client's own vault and the
/// verifier the server stores; the server never sees the key and the client never stores the verifier.
/// <para>
/// The vault key, the server token, the server-side salt, and the user's role live here in memory and nowhere
/// else. Signing out zeroes the key, so the material is gone rather than merely unreferenced.
/// </para>
/// <para>
/// The server token is not persisted, and never will be: login mints a fresh one, so a restart costs one login
/// and nothing has to be decrypted to get the client talking to the server again. Storing it would add a
/// credential on disk whose only reader is a path that already has a better answer.
/// </para>
/// <para>
/// When the server answers any request with 401, this service tears the local session down: the vault key is
/// zeroed and every browser session this client issued is revoked. The change password flow leads with a local
/// check, so a wrong current password is reported without touching the server.
/// </para>
/// </remarks>
public sealed class AuthService
{
    private const int MinimumNewPasswordLength = 4;

    private readonly AuthClient _authClient;
    private readonly SessionTokenProvider _sessionTokens;
    private readonly VaultKeyFile _vault;
    private readonly ServerTransport _transport;
    private readonly ILogger<AuthService> _logger;
    private readonly Lock _gate = new();

    private byte[]? _vaultKey;
    private byte[]? _salt;
    private string? _serverToken;
    private Guid? _userId;
    private string? _role;

    internal AuthService(
        AuthClient authClient,
        SessionTokenProvider sessionTokens,
        VaultKeyFile vault,
        ServerTransport transport,
        ILogger<AuthService> logger)
    {
        _authClient = authClient;
        _sessionTokens = sessionTokens;
        _vault = vault;
        _transport = transport;
        _logger = logger;
        _transport.SessionExpired += OnServerSessionExpired;
    }

    /// <summary>Reports whether the server holds a user yet.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>True when onboarding has happened.</returns>
    /// <exception cref="HttpRequestException">The server cannot be reached.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal Task<bool> IsOnboardedAsync(CancellationToken cancellationToken)
        => _authClient.IsOnboardedAsync(cancellationToken);

    /// <summary>Creates the first user and signs it in.</summary>
    /// <param name="username">The display name.</param>
    /// <param name="email">The login identifier.</param>
    /// <param name="password">The password to set.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The session token to hand the browser, or the reason the attempt failed. Never null.</returns>
    /// <exception cref="HttpRequestException">The server cannot be reached, or the signed-in identity cannot be read back.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal async Task<SignInResult> OnboardAsync(
        string username,
        string email,
        string password,
        CancellationToken cancellationToken)
    {
        AuthAttempt attempt = await _authClient.OnboardAsync(
            username, email, password, cancellationToken);

        return await CompleteSignInAsync(password, attempt, cancellationToken);
    }

    /// <summary>Signs a user in.</summary>
    /// <param name="email">The login identifier.</param>
    /// <param name="password">The password to check.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The session token to hand the browser, or the reason the attempt failed. Never null.</returns>
    /// <exception cref="HttpRequestException">The server cannot be reached, or the signed-in identity cannot be read back.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal async Task<SignInResult> LoginAsync(
        string email,
        string password,
        CancellationToken cancellationToken)
    {
        AuthAttempt attempt = await _authClient.LoginAsync(email, password, cancellationToken);

        return await CompleteSignInAsync(password, attempt, cancellationToken);
    }

    /// <summary>Raised after a user is signed in.</summary>
    /// <remarks>
    /// A notification, not a hook: whoever subscribes must not do work on the sign-in's thread, because the
    /// sign-in has already succeeded by the time this runs and nothing about it may be delayed or failed by a
    /// subscriber.
    /// </remarks>
    internal event Action? SignedIn;

    /// <summary>Ends the session.</summary>
    /// <param name="sessionToken">The session token to revoke.</param>
    internal void Logout(string sessionToken)
    {
        _sessionTokens.RevokeToken(sessionToken);

        lock (_gate)
            ClearSessionLocked();
    }

    /// <summary>Gets the key that unlocks this client's secret store.</summary>
    /// <remarks>Null when the user is not signed in, or when the vault could not be opened with the password the server accepted.</remarks>
    /// <returns>The vault key, or null when no vault is open. The caller does not own the array.</returns>
    internal byte[]? GetSessionKey()
    {
        lock (_gate)
            return _vaultKey;
    }

    /// <summary>Gets the token this client presents to the server.</summary>
    /// <returns>The token, or null when no user is signed in.</returns>
    internal string? GetServerToken()
    {
        lock (_gate)
            return _serverToken;
    }

    /// <summary>Gets the signed-in user's id.</summary>
    /// <returns>The id, or null when no user is signed in.</returns>
    internal Guid? GetUserId()
    {
        lock (_gate)
            return _userId;
    }

    /// <summary>Gets the signed-in user's role, as the server reports it.</summary>
    /// <returns>The role, or null when no user is signed in.</returns>
    internal string? GetRole()
    {
        lock (_gate)
            return _role;
    }

    /// <summary>Changes the signed-in user's password.</summary>
    /// <remarks>
    /// The current password is checked against the vault before any request goes out, so a wrong current
    /// password costs no network round trip. On success the vault is re-sealed under the new password, the
    /// server revokes every existing session including this client's, and the server's fresh token replaces the
    /// one held here.
    /// </remarks>
    /// <param name="currentPassword">The current password.</param>
    /// <param name="newPassword">The replacement. At least 4 characters.</param>
    /// <param name="cancellationToken">Cancels the request and the local work before it.</param>
    /// <returns>What happened. Never null.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal async Task<PasswordChangeOutcome> ChangePasswordAsync(
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(newPassword) || newPassword.Length < MinimumNewPasswordLength)
            return PasswordChangeOutcome.NewPasswordTooShort;

        byte[]? vaultKey;
        byte[]? salt;
        lock (_gate)
        {
            vaultKey = _vaultKey is null ? null : [.. _vaultKey];
            salt = _salt is null ? null : [.. _salt];
        }

        if (vaultKey is null || salt is null)
            return PasswordChangeOutcome.Failed;

        try
        {
            byte[] currentKey = PasswordHasher.DeriveKey(currentPassword, salt);

            byte[]? probe = null;
            try
            {
                probe = await _vault.OpenAsync(currentKey, cancellationToken);
            }
            catch (InvalidDataException)
            {
                // The vault does not open with the supplied password. The server would refuse the change
                // for the same reason, so there is nothing to re-seal either.
                return PasswordChangeOutcome.CurrentPasswordIncorrect;
            }
            catch (IOException exception)
            {
                // The vault exists but cannot be read right now. That is not evidence about the password.
                _logger.LogWarning(exception, "The vault could not be read for the local password check");
                return PasswordChangeOutcome.Failed;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(currentKey);
                if (probe is not null)
                    CryptographicOperations.ZeroMemory(probe);
            }

            byte[] newSalt = RandomNumberGenerator.GetBytes(16);
            byte[] newKey = PasswordHasher.DeriveKey(newPassword, newSalt);
            string newVerifier = PasswordHasher.HashWithSalt(newPassword, newSalt);

            try
            {
                await _vault.SealTemporaryAsync(vaultKey, newKey, cancellationToken);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                ZeroMemory(newKey);
                ZeroMemory(newSalt);
                _logger.LogError(exception, "The vault could not be staged under the new password; the change was not sent");
                return PasswordChangeOutcome.Failed;
            }

            ServerReply reply;
            try
            {
                reply = await SendPasswordChangeAsync(currentPassword, newSalt, newVerifier, cancellationToken);
            }
            catch (HttpRequestException exception)
            {
                // No answer, so the server may or may not have committed. The staged vault stays on disk;
                // the next sign-in adopts it if the password changed, and ignores it otherwise.
                _logger.LogWarning(exception, "The password change request failed in transit; the staged vault was kept");
                ZeroMemory(newKey);
                ZeroMemory(newSalt);
                return PasswordChangeOutcome.Failed;
            }

            if (reply.StatusCode == HttpStatusCode.OK)
            {
                PasswordChangedBody? changed = null;
                try
                {
                    changed = JsonSerializer.Deserialize<PasswordChangedBody>(reply.Body, SpondereJson.Options);
                }
                catch (JsonException exception)
                {
                    _logger.LogError(exception, "The password change response could not be parsed");
                }

                if (changed is null || string.IsNullOrEmpty(changed.AuthToken))
                {
                    // The server committed the change but the body is unusable. Keep the staged vault:
                    // the next sign-in adopts it if the password did change.
                    _logger.LogError("The password change succeeded but its response carried no usable token");
                    ZeroMemory(newKey);
                    ZeroMemory(newSalt);
                    return PasswordChangeOutcome.Failed;
                }

                try
                {
                    _vault.PromoteTemporary();
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // The password changed; the staged file is still on disk and the next sign-in adopts it.
                    _logger.LogError(exception, "The vault could not be re-sealed on disk; the staged copy will be adopted at the next sign-in");
                }

                lock (_gate)
                {
                    _serverToken = changed.AuthToken;
                    ZeroMemory(_salt);
                    _salt = newSalt;
                }

                ZeroMemory(newKey);
                return PasswordChangeOutcome.Changed;
            }

            // The server answered. Whatever it said, it did not commit, so the staged copy has no future.
            _vault.DeleteTemporary();
            ZeroMemory(newKey);
            ZeroMemory(newSalt);
            return PasswordChangeOutcome.Failed;
        }
        finally
        {
            ZeroMemory(vaultKey);
            ZeroMemory(salt);
        }
    }

    private Task<ServerReply> SendPasswordChangeAsync(
        string currentPassword,
        byte[] newSalt,
        string newVerifier,
        CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(
            new ChangePasswordBody(currentPassword, Convert.ToBase64String(newSalt), newVerifier),
            SpondereJson.Options);

        return _transport.SendForStatusAsync(HttpMethod.Post, "/auth/password", body, cancellationToken);
    }

    private async Task<SignInResult> CompleteSignInAsync(
        string password,
        AuthAttempt attempt,
        CancellationToken cancellationToken)
    {
        if (!attempt.Succeeded)
            return SignInResult.Rejected(attempt.Failure!.Value);

        byte[] loginKey = PasswordHasher.DeriveKey(password, attempt.Salt!);
        byte[]? vaultKey = null;
        string? previousToken = null;

        try
        {
            // A vault that cannot be opened with the password the server just accepted cannot be opened at
            // all from here. Sign-in still completes with the vault locked: credentials stay unreadable, which
            // is the safe failure, and the rest of the app keeps working.
            vaultKey = await OpenOrHealVaultAsync(loginKey, cancellationToken);

            // The transport reads the token per request, so the new token must be in place before
            // /auth/me goes out or the call is refused. The previous value is kept so a failure can
            // restore it; a session-expired clear during the call wins over the restore.
            lock (_gate)
            {
                previousToken = _serverToken;
                _serverToken = attempt.AuthToken;
            }

            // One round trip, one identity source: the browser asks /auth/status, which asks here.
            string meJson = await _transport.GetAsync("/auth/me", cancellationToken);
            AuthMeResponse me = JsonSerializer.Deserialize<AuthMeResponse>(meJson, SpondereJson.Options)
                ?? throw new InvalidOperationException("The server returned no identity.");

            string sessionToken = _sessionTokens.IssueToken(attempt.UserId);

            lock (_gate)
            {
                ZeroMemory(_vaultKey);
                ZeroMemory(_salt);

                // A copy, so the local is zeroed without emptying the session state.
                _vaultKey = vaultKey;
                vaultKey = null;
                _salt = attempt.Salt;
                _userId = attempt.UserId;
                _role = me.Role;
            }

            // Raised outside the gate: a subscriber that asks this service anything would otherwise deadlock on it.
            SignedIn?.Invoke();

            return SignInResult.Accepted(sessionToken);
        }
        catch
        {
            // Roll back only this attempt's token write, and only if nothing else touched it
            // (a session-expired clear during the call wins). The vault key and user state were
            // never committed on this path, so they need no rollback.
            lock (_gate)
            {
                if (_serverToken == attempt.AuthToken)
                    _serverToken = previousToken;
            }

            if (vaultKey is not null)
                ZeroMemory(vaultKey);
            throw;
        }
        finally
        {
            ZeroMemory(loginKey);
        }
    }

    private async Task<byte[]?> OpenOrHealVaultAsync(byte[] loginKey, CancellationToken cancellationToken)
    {
        if (_vault.Exists)
        {
            try
            {
                return await _vault.OpenAsync(loginKey, cancellationToken);
            }
            catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(exception, "The vault did not open with the password the server accepted; trying the staged copy");
            }
        }

        if (_vault.TemporaryExists)
        {
            byte[]? healed = null;
            try
            {
                healed = await _vault.OpenTemporaryAsync(loginKey, cancellationToken);
            }
            catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                _logger.LogError(exception, "The staged vault could not be opened");
            }

            if (healed is not null)
            {
                try
                {
                    _vault.PromoteTemporary();
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // The healed vault works for this session; the file is adopted on the next sign-in instead.
                    _logger.LogError(exception, "The staged vault could not replace the vault file");
                }

                return healed;
            }
        }

        if (!_vault.Exists)
        {
            try
            {
                return await _vault.CreateAsync(loginKey, cancellationToken);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _logger.LogError(exception, "The vault could not be created; credentials will be unavailable");
                return null;
            }
        }

        _logger.LogError("The vault exists but could not be opened and no staged copy could be adopted; credentials will be unavailable");
        return null;
    }

    private void OnServerSessionExpired(object? sender, EventArgs e)
    {
        lock (_gate)
            ClearSessionLocked();

        _sessionTokens.RevokeAll();
    }

    private void ClearSessionLocked()
    {
        ZeroMemory(_vaultKey);
        ZeroMemory(_salt);
        _vaultKey = null;
        _salt = null;
        _serverToken = null;
        _userId = null;
        _role = null;
    }

    private static void ZeroMemory(byte[]? bytes)
    {
        if (bytes is not null)
            CryptographicOperations.ZeroMemory(bytes);
    }

    /// <summary>Response body of the server's password change.</summary>
    private sealed record PasswordChangedBody(string AuthToken);

    /// <summary>Request body of the server's password change.</summary>
    private sealed record ChangePasswordBody(string CurrentPassword, string NewSalt, string NewVerifier);

    /// <summary>The server's identity answer.</summary>
    private sealed record AuthMeResponse(Guid UserId, string Username, string Email, string Role);
}

/// <summary>The outcome of a password change.</summary>
internal enum PasswordChangeOutcome
{
    /// <summary>The password was changed and the session token was swapped.</summary>
    Changed,

    /// <summary>The current password did not open the vault, so nothing was sent.</summary>
    CurrentPasswordIncorrect,

    /// <summary>The new password is shorter than the minimum.</summary>
    NewPasswordTooShort,

    /// <summary>The server refused the change, or the vault could not be re-sealed or reached.</summary>
    Failed,
}

/// <summary>The outcome of an onboarding or login attempt, as the browser sees it.</summary>
/// <remarks>The browser learns the session token and nothing else: the server token and the user id stay here.</remarks>
internal sealed class SignInResult
{
    private SignInResult(bool succeeded, string? sessionToken, AuthFailure? failure)
    {
        Succeeded = succeeded;
        SessionToken = sessionToken;
        Failure = failure;
    }

    /// <summary>Whether the user is signed in.</summary>
    internal bool Succeeded { get; }

    /// <summary>The session token to hand the browser, or null when the attempt failed.</summary>
    internal string? SessionToken { get; }

    /// <summary>The reason the attempt failed, or null when it succeeded.</summary>
    internal AuthFailure? Failure { get; }

    /// <summary>Creates a signed-in outcome.</summary>
    /// <param name="sessionToken">The session token for the browser.</param>
    /// <returns>The outcome. Never null.</returns>
    internal static SignInResult Accepted(string sessionToken)
        => new(true, sessionToken, null);

    /// <summary>Creates a refused outcome.</summary>
    /// <param name="failure">The reason the attempt failed.</param>
    /// <returns>The outcome. Never null.</returns>
    internal static SignInResult Rejected(AuthFailure failure)
        => new(false, null, failure);
}
