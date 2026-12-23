using System.Net.Http;
using System.Text.Json;
using Spondere.Abstractions.Infrastructure;

namespace Spondere.Client.Server;

/// <summary>Reaches the server's self-service routes over the transport.</summary>
/// <remarks>
/// Every route here acts on the caller and only the caller; there is no parameter that names another user.
/// The password change itself is not here: it needs the derived key material, which lives in
/// <see cref="Spondere.Client.Auth.AuthService"/>.
/// </remarks>
public sealed class UserClient
{
    private readonly ServerTransport _transport;

    internal UserClient(ServerTransport transport)
    {
        _transport = transport;
    }

    /// <summary>Reads the caller's identity.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The caller's id, name, email, and role. Never null.</returns>
    /// <exception cref="HttpRequestException">The server reports a failure status.</exception>
    internal async Task<AuthMeDto> GetMeAsync(CancellationToken cancellationToken)
    {
        string body = await _transport.GetAsync("/auth/me", cancellationToken);

        return ReplyJson.Read<AuthMeDto>(body);
    }

    /// <summary>Replaces the caller's display name and email.</summary>
    /// <param name="username">The new display name.</param>
    /// <param name="email">The new login identifier. Must not be in use by another account.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The caller's updated identity. Never null.</returns>
    /// <exception cref="ServerRefusedException">The server refused the update, with the reason in the message.</exception>
    /// <exception cref="HttpRequestException">The response reports a failure status with no readable reason.</exception>
    internal async Task<AuthMeDto> UpdateProfileAsync(string username, string email, CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(
            new UpdateProfileBody(username, email),
            SpondereJson.Options);

        ServerReply reply = await _transport.SendForStatusAsync(
            HttpMethod.Put, "/auth/profile", body, cancellationToken);

        return ReplyJson.Read<AuthMeDto>(ServerReplyGuard.EnsureSuccess(reply));
    }

    /// <summary>Request body for a profile update.</summary>
    /// <param name="Username">The new display name.</param>
    /// <param name="Email">The new login identifier.</param>
    private sealed record UpdateProfileBody(string Username, string Email);
}
