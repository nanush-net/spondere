namespace Spondere.Server.Auth;

/// <summary>Response body naming who the caller is.</summary>
/// <param name="UserId">The caller's user id.</param>
/// <param name="Username">The caller's display name.</param>
/// <param name="Email">The caller's login identifier.</param>
/// <param name="Role">The caller's role.</param>
internal sealed record AuthMeBody(Guid UserId, string Username, string Email, string Role);
