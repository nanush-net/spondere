using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core.Persistence;

namespace Spondere.Server.Auth;

/// <summary>Issues and validates the opaque auth tokens a client presents to this server.</summary>
/// <remarks>
/// An auth token proves a client is already authorised; it is issued at onboarding and at every login, and lives
/// until revoked. It is not the pairing token, which proves an admin authorised a new client and is consumed on
/// first use.
/// <para>
/// A token is 32 random bytes, base64. Only its SHA-256 hash is stored, so the file is not a credential list: a
/// reader of the file cannot reconstruct a usable token, the same reason a password file holds verifiers.
/// </para>
/// <para>
/// The registry is read at startup and held in memory; a change replaces the file atomically. Multiple clients are
/// supported by construction - the registry is keyed by token hash, so it holds one entry per issued token.
/// </para>
/// </remarks>
internal sealed class AuthTokenRegistry
{
    private readonly string _registryFilePath;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly Dictionary<string, AuthTokenEntry> _entriesByHash;

    private AuthTokenRegistry(string registryFilePath, Dictionary<string, AuthTokenEntry> entriesByHash)
    {
        _registryFilePath = registryFilePath;
        _entriesByHash = entriesByHash;
    }

    /// <summary>Loads the auth token registry from disk.</summary>
    /// <param name="registryFilePath">Path of the registry file.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The loaded registry. Empty when the file does not exist. Never null.</returns>
    /// <exception cref="JsonException">The file does not hold an auth token registry.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal static async Task<AuthTokenRegistry> LoadAsync(
        string registryFilePath,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(registryFilePath))
            return new AuthTokenRegistry(registryFilePath, []);

        string json = await File.ReadAllTextAsync(registryFilePath, cancellationToken);
        List<AuthTokenEntry> entries =
            JsonSerializer.Deserialize<List<AuthTokenEntry>>(json, SpondereJson.Options) ?? [];

        Dictionary<string, AuthTokenEntry> entriesByHash = entries.ToDictionary(
            entry => entry.TokenHash,
            StringComparer.Ordinal);

        return new AuthTokenRegistry(registryFilePath, entriesByHash);
    }

    /// <summary>Issues an auth token for a user.</summary>
    /// <param name="userId">The user the token authenticates.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The token to hand the client. Never null.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal async Task<string> IssueAsync(Guid userId, CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            string token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            AuthTokenEntry entry = new(Hash(token), userId, DateTimeOffset.UtcNow);

            List<AuthTokenEntry> snapshot;
            lock (_entriesByHash)
            {
                _entriesByHash[entry.TokenHash] = entry;
                snapshot = [.. _entriesByHash.Values];
            }

            await PersistAsync(snapshot, cancellationToken);
            return token;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Validates a presented auth token.</summary>
    /// <remarks>A token this server did not issue is an expected outcome, not a failure: it returns null.</remarks>
    /// <param name="token">The auth token the client presented.</param>
    /// <returns>The authenticated user's id, or null when the token is unknown.</returns>
    internal Guid? Validate(string token)
    {
        string tokenHash = Hash(token);

        lock (_entriesByHash)
        {
            return _entriesByHash.TryGetValue(tokenHash, out AuthTokenEntry? entry)
                ? entry.UserId
                : null;
        }
    }

    /// <summary>Revokes one issued token.</summary>
    /// <remarks>A token that is not in the registry is an expected outcome, not a failure: the caller wanted it gone and it is.</remarks>
    /// <param name="token">The token to revoke.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>True when the registry held the token; false when it did not.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal async Task<bool> RevokeAsync(string token, CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            List<AuthTokenEntry> snapshot;
            lock (_entriesByHash)
            {
                if (!_entriesByHash.Remove(Hash(token)))
                    return false;

                snapshot = [.. _entriesByHash.Values];
            }

            await PersistAsync(snapshot, cancellationToken);
            return true;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Revokes every token issued to a user.</summary>
    /// <remarks>
    /// The operation a password change needs: the tokens issued before it were authorised by a credential that no
    /// longer exists. It revokes the user's tokens rather than the user's account, so the user signs in again
    /// without an admin having to repair anything.
    /// </remarks>
    /// <param name="userId">The user whose tokens to revoke.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The number of tokens revoked. Zero when the user held none.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal async Task<int> RevokeUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            List<AuthTokenEntry> snapshot;
            int revoked = 0;

            lock (_entriesByHash)
            {
                string[] hashes = _entriesByHash.Values
                    .Where(entry => entry.UserId == userId)
                    .Select(entry => entry.TokenHash)
                    .ToArray();

                foreach (string hash in hashes)
                {
                    _entriesByHash.Remove(hash);
                    revoked++;
                }

                if (revoked == 0)
                    return 0;

                snapshot = [.. _entriesByHash.Values];
            }

            await PersistAsync(snapshot, cancellationToken);
            return revoked;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    private static string Hash(string token)
        => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private async Task PersistAsync(IReadOnlyList<AuthTokenEntry> entries, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_registryFilePath)!);
        string json = JsonSerializer.Serialize(entries, SpondereJson.Options);
        await AtomicWrite.WriteAllTextAsync(_registryFilePath, json, cancellationToken);
    }
}

/// <summary>One issued auth token, stored as its hash.</summary>
internal sealed class AuthTokenEntry
{
    /// <summary>Creates a registry entry.</summary>
    /// <param name="tokenHash">The hash of the issued token.</param>
    /// <param name="userId">The user the token authenticates.</param>
    /// <param name="createdAt">When the token was issued.</param>
    public AuthTokenEntry(string tokenHash, Guid userId, DateTimeOffset createdAt)
    {
        TokenHash = tokenHash;
        UserId = userId;
        CreatedAt = createdAt;
    }

    /// <summary>The hash of the issued token.</summary>
    public string TokenHash { get; }

    /// <summary>The user the token authenticates.</summary>
    public Guid UserId { get; }

    /// <summary>When the token was issued.</summary>
    public DateTimeOffset CreatedAt { get; }
}
