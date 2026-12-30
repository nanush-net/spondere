namespace Spondere.Client.Server;

// Wire shapes for the server's auth, admin, and self-service routes. Deserialized with
// SpondereJson.Options, which is snake_case, so property names match the server's exactly.
// Public because they appear in the hubs' public method signatures.

/// <summary>One user as the admin list reports them.</summary>
/// <param name="UserId">The user's immutable id.</param>
/// <param name="Username">The display name.</param>
/// <param name="Email">The login identifier.</param>
/// <param name="Role">The role: <c>admin</c> or <c>user</c>.</param>
/// <param name="CreatedAt">When the account was created.</param>
public sealed record AdminUserDto(Guid UserId, string Username, string Email, string Role, DateTimeOffset CreatedAt);

/// <summary>One issued auth session, identified by an opaque id.</summary>
/// <param name="Id">The session id, for revocation. Contains no recoverable secret.</param>
/// <param name="UserId">The user the session authenticates.</param>
/// <param name="CreatedAt">When the session was issued.</param>
public sealed record AdminSessionDto(string Id, Guid UserId, DateTimeOffset CreatedAt);

/// <summary>One issued pairing token, metadata only.</summary>
/// <param name="TokenId">The token's own id, used to revoke it.</param>
/// <param name="CreatedAt">When the token was issued.</param>
/// <param name="ExpiresAt">When the token stops working.</param>
public sealed record PairingTokenDto(string TokenId, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

/// <summary>A freshly issued pairing token, returned exactly once.</summary>
/// <param name="Token">The pairing token string to hand to the new client.</param>
/// <param name="ExpiresAt">When the token stops working.</param>
public sealed record IssuedPairingTokenDto(string Token, DateTimeOffset ExpiresAt);

/// <summary>The addresses an issued pairing token may carry, as host and port.</summary>
/// <param name="Addresses">Every address the server is configured to listen on.</param>
public sealed record PairingAddressesDto(IReadOnlyList<string> Addresses);

/// <summary>The pairing addresses the admin may issue a token for, as the browser sees them.</summary>
/// <param name="Addresses">Every address the server is configured to listen on.</param>
/// <param name="Connected">The host and port this client is connected to, or null when it cannot be read.</param>
public sealed record PairingTargetsDto(IReadOnlyList<string> Addresses, string? Connected);

/// <summary>The caller's own identity, as the server reports it.</summary>
/// <param name="UserId">The caller's id.</param>
/// <param name="Username">The display name.</param>
/// <param name="Email">The login identifier.</param>
/// <param name="Role">The role: <c>admin</c> or <c>user</c>.</param>
public sealed record AuthMeDto(Guid UserId, string Username, string Email, string Role);
