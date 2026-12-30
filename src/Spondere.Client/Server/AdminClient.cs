using System.Net.Http;
using System.Text.Json;
using Spondere.Abstractions.Infrastructure;

namespace Spondere.Client.Server;

/// <summary>Reaches the server's admin-only routes over the transport.</summary>
/// <remarks>
/// The server authorizes every one of these routes against the caller's role; these methods carry no client-side
/// check. A non-admin caller learns it from the refusal, not from the client hiding the call.
/// </remarks>
public sealed class AdminClient
{
    private readonly ServerTransport _transport;

    internal AdminClient(ServerTransport transport)
    {
        _transport = transport;
    }

    /// <summary>Creates a user.</summary>
    /// <param name="username">The display name.</param>
    /// <param name="email">The login identifier.</param>
    /// <param name="password">The initial password. At least four characters, enforced by the server.</param>
    /// <param name="role">The role: <c>admin</c> or <c>user</c>.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The created user. Never null.</returns>
    /// <exception cref="ServerRefusedException">The server refused the request, with its reason in the message.</exception>
    /// <exception cref="HttpRequestException">The response reports a failure status with no readable reason.</exception>
    internal async Task<AdminUserDto> CreateUserAsync(
        string username,
        string email,
        string password,
        string role,
        CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(
            new CreateUserBody(username, email, password, role),
            SpondereJson.Options);

        ServerReply reply = await _transport.SendForStatusAsync(
            HttpMethod.Post, "/admin/users", body, cancellationToken);

        return ReplyJson.Read<AdminUserDto>(ServerReplyGuard.EnsureSuccess(reply));
    }

    /// <summary>Lists the users without their credentials.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>Every user. Empty when none exist. Never null.</returns>
    /// <exception cref="ServerRefusedException">The server refused the read, with the reason in the message.</exception>
    /// <exception cref="HttpRequestException">The response reports a failure status with no readable reason.</exception>
    internal async Task<IReadOnlyList<AdminUserDto>> ListUsersAsync(CancellationToken cancellationToken)
    {
        ServerReply reply = await _transport.SendForStatusAsync(
            HttpMethod.Get, "/admin/users", null, cancellationToken);

        return ReplyJson.Read<List<AdminUserDto>>(ServerReplyGuard.EnsureSuccess(reply));
    }

    /// <summary>Removes a user: the server archives their directory, revokes their sessions, and deletes the record.</summary>
    /// <param name="userId">The id of the user to remove.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <exception cref="ServerRefusedException">The server refused: self-removal or last-admin removal, with the reason in the message.</exception>
    /// <exception cref="HttpRequestException">The response reports a failure status with no readable reason.</exception>
    internal async Task RemoveUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        ServerReply reply = await _transport.SendForStatusAsync(
            HttpMethod.Delete, $"/admin/users/{userId}", null, cancellationToken);

        ServerReplyGuard.EnsureSuccess(reply);
    }

    /// <summary>Lists every issued session.</summary>
    /// <param name="userId">When set, only sessions issued to this user are returned.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The sessions, oldest first. Empty when none exist. Never null.</returns>
    /// <exception cref="ServerRefusedException">The server refused the read, with the reason in the message.</exception>
    /// <exception cref="HttpRequestException">The response reports a failure status with no readable reason.</exception>
    internal async Task<IReadOnlyList<AdminSessionDto>> ListSessionsAsync(Guid? userId, CancellationToken cancellationToken)
    {
        string path = userId.HasValue
            ? $"/admin/sessions?userId={userId.Value}"
            : "/admin/sessions";

        ServerReply reply = await _transport.SendForStatusAsync(
            HttpMethod.Get, path, null, cancellationToken);

        return ReplyJson.Read<List<AdminSessionDto>>(ServerReplyGuard.EnsureSuccess(reply));
    }

    /// <summary>Revokes one session by its listed id.</summary>
    /// <param name="sessionId">The session id from <see cref="ListSessionsAsync"/>.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <exception cref="ServerRefusedException">The server refused the revocation, with the reason in the message.</exception>
    /// <exception cref="HttpRequestException">The response reports a failure status with no readable reason.</exception>
    internal async Task RevokeSessionAsync(string sessionId, CancellationToken cancellationToken)
    {
        ServerReply reply = await _transport.SendForStatusAsync(
            HttpMethod.Delete,
            $"/admin/sessions?id={Uri.EscapeDataString(sessionId)}",
            null,
            cancellationToken);

        ServerReplyGuard.EnsureSuccess(reply);
    }

    /// <summary>Lists the addresses the server is configured to listen on.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The host and port of every configured address. Never null.</returns>
    /// <exception cref="ServerRefusedException">The server refused the request, with the reason in the message.</exception>
    /// <exception cref="HttpRequestException">The response reports a failure status with no readable reason.</exception>
    internal async Task<PairingAddressesDto> GetPairingAddressesAsync(CancellationToken cancellationToken)
    {
        ServerReply reply = await _transport.SendForStatusAsync(
            HttpMethod.Get, "/admin/pairing-addresses", null, cancellationToken);

        return ReplyJson.Read<PairingAddressesDto>(ServerReplyGuard.EnsureSuccess(reply));
    }

    /// <summary>Issues a pairing token.</summary>
    /// <param name="address">The address the token should carry, one of <see cref="GetPairingAddressesAsync"/>'s results. Null to let the server use the address the request arrived on.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The issued token. Returned exactly once; the server keeps only its hash.</returns>
    /// <exception cref="ServerRefusedException">The server refused the request, with the reason in the message.</exception>
    /// <exception cref="HttpRequestException">The response reports a failure status with no readable reason.</exception>
    internal async Task<IssuedPairingTokenDto> IssuePairingTokenAsync(string? address, CancellationToken cancellationToken)
    {
        string? body = address is null
            ? null
            : JsonSerializer.Serialize(new IssuePairingTokenBody(address), SpondereJson.Options);

        ServerReply reply = await _transport.SendForStatusAsync(
            HttpMethod.Post, "/admin/pairing-tokens", body, cancellationToken);

        return ReplyJson.Read<IssuedPairingTokenDto>(ServerReplyGuard.EnsureSuccess(reply));
    }

    /// <summary>Lists the unexpired pairing tokens, metadata only.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The issued, unexpired tokens. Empty when none exist. Never null.</returns>
    /// <exception cref="ServerRefusedException">The server refused the read, with the reason in the message.</exception>
    /// <exception cref="HttpRequestException">The response reports a failure status with no readable reason.</exception>
    internal async Task<IReadOnlyList<PairingTokenDto>> ListPairingTokensAsync(CancellationToken cancellationToken)
    {
        ServerReply reply = await _transport.SendForStatusAsync(
            HttpMethod.Get, "/admin/pairing-tokens", null, cancellationToken);

        return ReplyJson.Read<List<PairingTokenDto>>(ServerReplyGuard.EnsureSuccess(reply));
    }

    /// <summary>Revokes a pairing token. An unknown or expired id is a silent success, by the server's contract.</summary>
    /// <param name="tokenId">The token's own id, as listed.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <exception cref="HttpRequestException">The server reports a failure status.</exception>
    internal async Task RevokePairingTokenAsync(string tokenId, CancellationToken cancellationToken)
    {
        ServerReply reply = await _transport.SendForStatusAsync(
            HttpMethod.Delete, $"/admin/pairing-tokens/{Uri.EscapeDataString(tokenId)}", null, cancellationToken);

        ServerReplyGuard.EnsureSuccess(reply);
    }

    /// <summary>Request body for creating a user.</summary>
    /// <param name="Username">The display name.</param>
    /// <param name="Email">The login identifier.</param>
    /// <param name="Password">The initial password.</param>
    /// <param name="Role">The role to assign.</param>
    private sealed record CreateUserBody(string Username, string Email, string Password, string Role);

    /// <summary>Request body for issuing a pairing token.</summary>
    /// <param name="Address">The address the token should carry, as host and port.</param>
    private sealed record IssuePairingTokenBody(string Address);
}
