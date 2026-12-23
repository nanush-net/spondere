using System.Security.Cryptography;
using System.Text;

namespace Spondere.Client.Auth;

/// <summary>Issues and validates the opaque session tokens the browser presents.</summary>
/// <remarks>
/// A token is 32 random bytes, base64. Only its hash is kept, in memory, so the map is not a credential list and a
/// process restart ends every session - the user logs in again. That is the intended lifetime: a session belongs
/// to a running client process.
/// </remarks>
internal sealed class SessionTokenProvider
{
    private readonly Dictionary<string, Guid> _userIdsByHash = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    /// <summary>Issues a session token for a user.</summary>
    /// <param name="userId">The user the token authenticates.</param>
    /// <returns>The token to hand the browser. Never null.</returns>
    internal string IssueToken(Guid userId)
    {
        string token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

        lock (_gate)
            _userIdsByHash[Hash(token)] = userId;

        return token;
    }

    /// <summary>Validates a presented token.</summary>
    /// <param name="token">The token the browser presented.</param>
    /// <returns>The authenticated user's id, or null when the token is unknown.</returns>
    internal Guid? ValidateToken(string token)
    {
        string tokenHash = Hash(token);

        lock (_gate)
        {
            return _userIdsByHash.TryGetValue(tokenHash, out Guid userId)
                ? userId
                : null;
        }
    }

    /// <summary>Ends a session.</summary>
    /// <param name="token">The token to revoke.</param>
    internal void RevokeToken(string token)
    {
        lock (_gate)
            _userIdsByHash.Remove(Hash(token));
    }

    /// <summary>Ends every session this provider has issued.</summary>
    /// <remarks>Used when the server has revoked the client itself; leaving any browser session standing would contradict that.</remarks>
    internal void RevokeAll()
    {
        lock (_gate)
            _userIdsByHash.Clear();
    }

    private static string Hash(string token)
        => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
