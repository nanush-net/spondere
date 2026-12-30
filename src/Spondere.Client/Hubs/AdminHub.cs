using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Spondere.Client.Configuration;
using Spondere.Client.Server;

namespace Spondere.Client.Hubs;

/// <summary>The hub the browser holds for admin operations: users, sessions, and pairing tokens.</summary>
/// <remarks>
/// Authorization is the server's job: every call passes through to the server, which enforces the admin role.
/// This hub adds no checks of its own and holds no state. A refusal from the server reaches the browser as
/// the error text of a <see cref="HubResult{T}"/>; anything else is a failure, not a refusal.
/// </remarks>
[Authorize]
public sealed class AdminHub : Hub
{
    private readonly AdminClient _admin;
    private readonly ClientSettings _settings;

    /// <summary>Creates the hub over the admin proxy.</summary>
    /// <param name="admin">The proxy to the server's admin routes.</param>
    /// <param name="settings">The client's settings, which name the server this client is connected to.</param>
    public AdminHub(AdminClient admin, ClientSettings settings)
    {
        _admin = admin;
        _settings = settings;
    }

    /// <summary>Creates a user.</summary>
    /// <param name="username">The display name.</param>
    /// <param name="email">The login identifier.</param>
    /// <param name="password">The initial password. At least four characters.</param>
    /// <param name="role">The role: <c>admin</c> or <c>user</c>.</param>
    /// <returns>The created user, or the server's refusal.</returns>
    public Task<HubResult<AdminUserDto>> CreateUser(string username, string email, string password, string role)
        => HubCalls.TryAsync(() => _admin.CreateUserAsync(username, email, password, role, Context.ConnectionAborted));

    /// <summary>Lists the users, without their credentials.</summary>
    /// <returns>Every user. Never null.</returns>
    public Task<IReadOnlyList<AdminUserDto>> ListUsers()
        => _admin.ListUsersAsync(Context.ConnectionAborted);

    /// <summary>Removes a user: archives their directory, revokes their sessions, deletes the record.</summary>
    /// <param name="userId">The id of the user to remove.</param>
    /// <returns>True on removal, or the server's refusal.</returns>
    public Task<HubResult<bool>> RemoveUser(Guid userId)
        => HubCalls.TryAsync(async () =>
        {
            await _admin.RemoveUserAsync(userId, Context.ConnectionAborted);
            return true;
        });

    /// <summary>Lists issued sessions, optionally for one user.</summary>
    /// <param name="userId">When set, only sessions issued to this user are returned.</param>
    /// <returns>The sessions, oldest first. Never null.</returns>
    public Task<IReadOnlyList<AdminSessionDto>> ListSessions(Guid? userId)
        => _admin.ListSessionsAsync(userId, Context.ConnectionAborted);

    /// <summary>Revokes one session by its listed id.</summary>
    /// <param name="sessionId">The session id from <see cref="ListSessions"/>.</param>
    /// <returns>True on success, or the server's refusal.</returns>
    public Task<HubResult<bool>> RevokeSession(string sessionId)
        => HubCalls.TryAsync(async () =>
        {
            await _admin.RevokeSessionAsync(sessionId, Context.ConnectionAborted);
            return true;
        });

    /// <summary>Lists the addresses an issued pairing token may carry, plus the one this client is connected to.</summary>
    /// <returns>The configured listen addresses and the connected address.</returns>
    /// <exception cref="ServerRefusedException">The server refused the read.</exception>
    public async Task<PairingTargetsDto> GetPairingAddresses()
    {
        PairingAddressesDto server = await _admin.GetPairingAddressesAsync(Context.ConnectionAborted);
        return new PairingTargetsDto(server.Addresses, HostPort(_settings.ServerUrl));
    }

    /// <summary>Issues a pairing token.</summary>
    /// <param name="address">The address the token should carry, as listed by <see cref="GetPairingAddresses"/>. Null lets the server use the address the request arrived on.</param>
    /// <returns>The token, shown once, or the server's refusal.</returns>
    public Task<HubResult<IssuedPairingTokenDto>> IssuePairingToken(string? address)
        => HubCalls.TryAsync(() => _admin.IssuePairingTokenAsync(address, Context.ConnectionAborted));

    /// <summary>Reduces a server URL to its host and port, matching the server's normalization.</summary>
    private static string? HostPort(string serverUrl)
        => Uri.TryCreate(serverUrl, UriKind.Absolute, out Uri? uri) && !string.IsNullOrEmpty(uri.Host)
            ? $"{uri.Host}:{uri.Port}"
            : null;

    /// <summary>Lists the unexpired pairing tokens, metadata only.</summary>
    /// <returns>The issued, unexpired tokens. Never null.</returns>
    public Task<IReadOnlyList<PairingTokenDto>> ListPairingTokens()
        => _admin.ListPairingTokensAsync(Context.ConnectionAborted);

    /// <summary>Revokes a pairing token. An unknown or expired id is a silent success.</summary>
    /// <param name="tokenId">The token's own id, as listed.</param>
    public Task RevokePairingToken(string tokenId)
        => _admin.RevokePairingTokenAsync(tokenId, Context.ConnectionAborted);
}
