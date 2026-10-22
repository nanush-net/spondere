using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Spondere.Core.Persistence;

namespace Spondere.Client.Auth;

/// <summary>Reaches the server's auth endpoints.</summary>
/// <remarks>
/// A separate client from the data transport, because these three calls are the only ones made before a token
/// exists. They are also the only calls whose expected outcomes include "the password was wrong" and "too many
/// attempts" - so they report the response's status rather than throwing on it.
/// </remarks>
internal sealed class AuthClient
{
    private static readonly JsonSerializerOptions WireJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    private readonly HttpClient _httpClient;
    private readonly string _serverUrl;

    internal AuthClient(HttpClient httpClient, string serverUrl)
    {
        _httpClient = httpClient;
        _serverUrl = serverUrl;
    }

    /// <summary>Asks the server whether onboarding has happened.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>True when the server holds at least one user.</returns>
    /// <exception cref="HttpRequestException">The server reports a failure status or cannot be reached.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal async Task<bool> IsOnboardedAsync(CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await _httpClient.GetAsync(
            $"{_serverUrl}/auth/status", cancellationToken);

        response.EnsureSuccessStatusCode();

        string json = await response.Content.ReadAsStringAsync(cancellationToken);
        return JsonSerializer.Deserialize<AuthStatusBody>(json, WireJsonOptions)!.Onboarded;
    }

    /// <summary>Sends the onboarding request.</summary>
    /// <param name="username">The display name.</param>
    /// <param name="email">The login identifier.</param>
    /// <param name="password">The password to set.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The token and user id, or the reason the server refused. Never null.</returns>
    /// <exception cref="HttpRequestException">The server reports a status this method does not model.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal Task<AuthAttempt> OnboardAsync(
        string username,
        string email,
        string password,
        CancellationToken cancellationToken)
        => PostAsync("/auth/onboard", new OnboardBody(username, email, password), cancellationToken);

    /// <summary>Sends the login request.</summary>
    /// <param name="email">The login identifier.</param>
    /// <param name="password">The password to check.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The token and user id, or the reason the server refused. Never null.</returns>
    /// <exception cref="HttpRequestException">The server reports a status this method does not model.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal Task<AuthAttempt> LoginAsync(string email, string password, CancellationToken cancellationToken)
        => PostAsync("/auth/login", new LoginBody(email, password), cancellationToken);

    private async Task<AuthAttempt> PostAsync(
        string path,
        object body,
        CancellationToken cancellationToken)
    {
        using StringContent content = new(
            JsonSerializer.Serialize(body, WireJsonOptions),
            Encoding.UTF8,
            "application/json");

        using HttpResponseMessage response = await _httpClient.PostAsync(
            $"{_serverUrl}{path}", content, cancellationToken);

        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized)
            return AuthAttempt.Rejected(AuthFailure.Rejected);

        if (response.StatusCode == HttpStatusCode.TooManyRequests)
            return AuthAttempt.Rejected(AuthFailure.Throttled);

        response.EnsureSuccessStatusCode();

        string json = await response.Content.ReadAsStringAsync(cancellationToken);
        AuthResultBody result = JsonSerializer.Deserialize<AuthResultBody>(json, WireJsonOptions)!;

        return AuthAttempt.Accepted(
            result.AuthToken,
            result.UserId,
            Convert.FromBase64String(result.Salt));
    }

    /// <summary>Request body for onboarding.</summary>
    private sealed record OnboardBody(string Username, string Email, string Password);

    /// <summary>Request body for login.</summary>
    private sealed record LoginBody(string Email, string Password);

    /// <summary>Response body reporting whether onboarding has happened.</summary>
    private sealed record AuthStatusBody(bool Onboarded);

    /// <summary>Response body carrying a token, the user it authenticates, and the salt its password was derived with.</summary>
    private sealed record AuthResultBody(string AuthToken, Guid UserId, string Salt);
}

/// <summary>Why the server refused an onboarding or login attempt.</summary>
internal enum AuthFailure
{
    /// <summary>The server rejected the credentials or the onboarding request.</summary>
    Rejected,

    /// <summary>Too many failed attempts from this source; the caller has to wait.</summary>
    Throttled
}

/// <summary>The outcome of one onboarding or login request.</summary>
/// <remarks>Refusal is an expected outcome of these two calls, so it is a value rather than an exception.</remarks>
internal sealed class AuthAttempt
{
    private AuthAttempt(bool succeeded, string? authToken, Guid userId, byte[]? salt, AuthFailure? failure)
    {
        Succeeded = succeeded;
        AuthToken = authToken;
        UserId = userId;
        Salt = salt;
        Failure = failure;
    }

    /// <summary>Whether the server accepted the attempt.</summary>
    internal bool Succeeded { get; }

    /// <summary>The opaque token the server issued, or null when the attempt failed.</summary>
    internal string? AuthToken { get; }

    /// <summary>The authenticated user's id, or <see cref="Guid.Empty"/> when the attempt failed.</summary>
    internal Guid UserId { get; }

    /// <summary>The salt the server derived this user's password with, or null when the attempt failed.</summary>
    internal byte[]? Salt { get; }

    /// <summary>The reason the server refused, or null when the attempt succeeded.</summary>
    internal AuthFailure? Failure { get; }

    /// <summary>Creates an accepted outcome.</summary>
    /// <param name="authToken">The token the server issued.</param>
    /// <param name="userId">The authenticated user's id.</param>
    /// <param name="salt">The salt the server derived the password with.</param>
    /// <returns>The outcome. Never null.</returns>
    internal static AuthAttempt Accepted(string authToken, Guid userId, byte[] salt)
        => new(true, authToken, userId, salt, null);

    /// <summary>Creates a refused outcome.</summary>
    /// <param name="failure">The reason the server refused.</param>
    /// <returns>The outcome. Never null.</returns>
    internal static AuthAttempt Rejected(AuthFailure failure)
        => new(false, null, Guid.Empty, null, failure);
}
