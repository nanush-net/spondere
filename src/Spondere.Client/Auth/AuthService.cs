using System.Security.Cryptography;
using Spondere.Core.Crypto;

namespace Spondere.Client.Auth;

/// <summary>Holds the signed-in user's key material and answers the questions the rest of the client asks.</summary>
/// <remarks>
/// The password is the single input. One derivation gives the key that unlocks this client's own secret store and
/// the verifier the server stores; the server never sees the key and the client never stores the verifier.
/// <para>
/// The session key, the server token, and the user id live here in memory and nowhere else. Signing out zeroes the
/// key, so the material is gone rather than merely unreferenced.
/// </para>
/// <para>
/// The server token is not persisted, and never will be: login mints a fresh one, so a restart costs one login and
/// nothing has to be decrypted to get the client talking to the server again. Storing it would add a credential on
/// disk whose only reader is a path that already has a better answer.
/// </para>
/// </remarks>
internal sealed class AuthService
{
    private readonly AuthClient _authClient;
    private readonly SessionTokenProvider _sessionTokens;
    private readonly Lock _gate = new();

    private byte[]? _sessionKey;
    private string? _serverToken;
    private Guid? _userId;

    internal AuthService(AuthClient authClient, SessionTokenProvider sessionTokens)
    {
        _authClient = authClient;
        _sessionTokens = sessionTokens;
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
    /// <exception cref="HttpRequestException">The server cannot be reached.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal async Task<SignInResult> OnboardAsync(
        string username,
        string email,
        string password,
        CancellationToken cancellationToken)
    {
        AuthAttempt attempt = await _authClient.OnboardAsync(
            username, email, password, cancellationToken);

        if (!attempt.Succeeded)
            return SignInResult.Rejected(attempt.Failure!.Value);

        // The server minted the salt and stored it in the user record; it comes back here so this process
        // derives the same key it will derive at every later login.
        byte[] encryptionKey = PasswordHasher.DeriveKey(password, attempt.Salt!);

        try
        {
            string sessionToken = Adopt(encryptionKey, attempt);
            return SignInResult.Accepted(sessionToken);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(encryptionKey);
        }
    }

    /// <summary>Signs a user in.</summary>
    /// <param name="email">The login identifier.</param>
    /// <param name="password">The password to check.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The session token to hand the browser, or the reason the attempt failed. Never null.</returns>
    /// <exception cref="HttpRequestException">The server cannot be reached.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal async Task<SignInResult> LoginAsync(
        string email,
        string password,
        CancellationToken cancellationToken)
    {
        AuthAttempt attempt = await _authClient.LoginAsync(email, password, cancellationToken);

        if (!attempt.Succeeded)
            return SignInResult.Rejected(attempt.Failure!.Value);

        // The key is derived from the password the user just typed and the salt the server returned with the
        // verifier it just checked - one derivation each, neither side sending the other a key.
        byte[] encryptionKey = PasswordHasher.DeriveKey(password, attempt.Salt!);

        try
        {
            string sessionToken = Adopt(encryptionKey, attempt);
            return SignInResult.Accepted(sessionToken);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(encryptionKey);
        }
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
        {
            if (_sessionKey is not null)
                CryptographicOperations.ZeroMemory(_sessionKey);

            _sessionKey = null;
            _serverToken = null;
            _userId = null;
        }
    }

    /// <summary>Gets the key that unlocks this client's secret store.</summary>
    /// <returns>The key, or null when no user is signed in. The caller does not own the array.</returns>
    internal byte[]? GetSessionKey()
    {
        lock (_gate)
            return _sessionKey;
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

    private string Adopt(byte[] encryptionKey, AuthAttempt attempt)
    {
        string sessionToken = _sessionTokens.IssueToken(attempt.UserId);

        lock (_gate)
        {
            if (_sessionKey is not null)
                CryptographicOperations.ZeroMemory(_sessionKey);

            // A copy, so the caller's array can be zeroed without emptying the session key.
            _sessionKey = [.. encryptionKey];
            _serverToken = attempt.AuthToken;
            _userId = attempt.UserId;
        }

        // Raised outside the lock: a subscriber that asks this service anything would otherwise deadlock on the
        // gate it just left.
        SignedIn?.Invoke();

        return sessionToken;
    }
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
