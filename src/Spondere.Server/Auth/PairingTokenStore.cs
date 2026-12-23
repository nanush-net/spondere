using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core.Persistence;

namespace Spondere.Server.Auth;

/// <summary>Issues and consumes the one-time tokens that authorise a new client to enrol.</summary>
/// <remarks>
/// A pairing token is the opposite of an auth token: an auth token proves a client is already authorised and lives
/// until revoked, while a pairing token proves an admin authorised a new client and dies on first use.
/// <para>
/// Only the secret's hash is stored, so the file cannot be used to enrol. Nothing else is kept: the fingerprint
/// lives in the token string the admin hands over, and the client compares it during the handshake, so storing it
/// here would be a second copy of a public value that no code reads.
/// </para>
/// <para>
/// The token string is <c>spondere://pair?addr=...&amp;fp=...&amp;secret=...</c>: one string the admin can hand over
/// out of band, carrying everything the client needs to prove both directions of trust.
/// </para>
/// </remarks>
internal sealed class PairingTokenStore
{
    private const string Scheme = "spondere://pair";
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    private readonly string _filePath;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly Dictionary<string, PairingTokenEntry> _entriesById;

    private PairingTokenStore(string filePath, Dictionary<string, PairingTokenEntry> entriesById)
    {
        _filePath = filePath;
        _entriesById = entriesById;
    }

    /// <summary>Loads the issued pairing tokens from disk.</summary>
    /// <param name="filePath">Path of the pairing token file.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The loaded store. Empty when the file does not exist. Never null.</returns>
    /// <exception cref="JsonException">The file does not hold a pairing token set.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal static async Task<PairingTokenStore> LoadAsync(string filePath, CancellationToken cancellationToken)
    {
        if (!File.Exists(filePath))
            return new PairingTokenStore(filePath, []);

        string json = await File.ReadAllTextAsync(filePath, cancellationToken);
        List<PairingTokenEntry> entries =
            JsonSerializer.Deserialize<List<PairingTokenEntry>>(json, SpondereJson.Options) ?? [];

        Dictionary<string, PairingTokenEntry> entriesById = entries.ToDictionary(
            entry => entry.TokenId,
            StringComparer.Ordinal);

        return new PairingTokenStore(filePath, entriesById);
    }

    /// <summary>Lists the issued, unexpired pairing tokens.</summary>
    /// <remarks>
    /// Expired entries are dropped from the in-memory set and from future reads, but this read never writes to
    /// disk: persisting happens on the mutating operations only. Expired entries left in the file are filtered on
    /// every load, so the file converges on the next write.
    /// </remarks>
    /// <returns>One summary per unexpired issued token. Empty when none are held. Never null.</returns>
    internal Task<IReadOnlyList<PairingTokenSummary>> ListAsync()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;

        lock (_entriesById)
        {
            string[] expired = _entriesById.Values
                .Where(entry => entry.ExpiresAt <= now)
                .Select(entry => entry.TokenId)
                .ToArray();

            foreach (string id in expired)
                _entriesById.Remove(id);

            List<PairingTokenSummary> summaries = _entriesById.Values
                .OrderBy(entry => entry.CreatedAt)
                .ThenBy(entry => entry.TokenId, StringComparer.Ordinal)
                .Select(entry => new PairingTokenSummary(entry.TokenId, entry.CreatedAt, entry.ExpiresAt))
                .ToList();

            return Task.FromResult<IReadOnlyList<PairingTokenSummary>>(summaries);
        }
    }

    /// <summary>Revokes an issued pairing token by id.</summary>
    /// <remarks>An id that matches no entry, or an entry that has expired, is an expected outcome, not a failure: the revocation is a no-op success.</remarks>
    /// <param name="id">The entry's own id, as listed by <see cref="ListAsync"/>.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    internal async Task RevokeAsync(string id, CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            bool removed;
            List<PairingTokenEntry> snapshot;

            lock (_entriesById)
            {
                removed = _entriesById.Remove(id);
                snapshot = removed ? [.. _entriesById.Values] : [];
            }

            if (removed)
                await PersistAsync(snapshot, cancellationToken);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Issues a pairing token for a server address and certificate.</summary>
    /// <remarks>The fingerprint reaches the client through the token string, not through the stored entry.</remarks>
    /// <param name="address">The address the client should reach, as host and port.</param>
    /// <param name="fingerprint">The SHA-256 fingerprint of the certificate the server presents.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The token string to hand over, and when it expires. Never null.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal async Task<(string token, DateTimeOffset expiresAt)> IssueAsync(
        string address,
        string fingerprint,
        CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            string secret = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            DateTimeOffset expiresAt = DateTimeOffset.UtcNow.Add(Lifetime);

            PairingTokenEntry entry = new(
                Guid.NewGuid().ToString("N"),
                Hash(secret),
                DateTimeOffset.UtcNow,
                expiresAt);

            List<PairingTokenEntry> snapshot;
            lock (_entriesById)
            {
                _entriesById[entry.TokenId] = entry;
                snapshot = [.. _entriesById.Values];
            }

            await PersistAsync(snapshot, cancellationToken);

            return (Format(address, fingerprint, secret), expiresAt);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Consumes a pairing secret, authorising one enrolment.</summary>
    /// <remarks>
    /// Consumption is atomic with the check: the entry is removed in the same scope that finds it, so two clients
    /// presenting the same secret cannot both enrol. An expired token is removed and refused.
    /// The stored entry holds no fingerprint, so this reports only whether the secret authorised an enrolment. The
    /// client already holds the fingerprint it must see - it arrived in the token string - and compares it during
    /// the handshake, before this route is reached.
    /// </remarks>
    /// <param name="secret">The secret the client presented.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>True when the secret authorised an enrolment; false when it was unknown, expired, or already used.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal async Task<bool> ConsumeAsync(string secret, CancellationToken cancellationToken)
    {
        string secretHash = Hash(secret);

        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            PairingTokenEntry? entry;
            List<PairingTokenEntry> snapshot;

            lock (_entriesById)
            {
                entry = _entriesById.Values.FirstOrDefault(
                    candidate => string.Equals(candidate.SecretHash, secretHash, StringComparison.Ordinal));

                if (entry is null)
                    return false;

                _entriesById.Remove(entry.TokenId);
                snapshot = [.. _entriesById.Values];
            }

            await PersistAsync(snapshot, cancellationToken);

            return entry.ExpiresAt > DateTimeOffset.UtcNow;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    private static string Format(string address, string fingerprint, string secret)
        => $"{Scheme}?addr={Uri.EscapeDataString(address)}&fp={fingerprint}&secret={secret}";

    private static string Hash(string secret)
        => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    private async Task PersistAsync(IReadOnlyList<PairingTokenEntry> entries, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
        string json = JsonSerializer.Serialize(entries, SpondereJson.Options);
        await AtomicWrite.WriteAllTextAsync(_filePath, json, cancellationToken);
    }
}

/// <summary>One listed pairing token, carrying metadata only.</summary>
internal sealed record PairingTokenSummary(string TokenId, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

/// <summary>One issued pairing token, stored as its secret's hash.</summary>
internal sealed class PairingTokenEntry
{
    /// <summary>Creates a pairing token entry.</summary>
    /// <param name="tokenId">The entry's own id.</param>
    /// <param name="secretHash">The hash of the secret the token carries.</param>
    /// <param name="createdAt">When the token was issued.</param>
    /// <param name="expiresAt">When the token stops being usable.</param>
    public PairingTokenEntry(
        string tokenId,
        string secretHash,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        TokenId = tokenId;
        SecretHash = secretHash;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    /// <summary>The entry's own id.</summary>
    public string TokenId { get; }

    /// <summary>The hash of the secret the token carries.</summary>
    public string SecretHash { get; }

    /// <summary>When the token was issued.</summary>
    public DateTimeOffset CreatedAt { get; }

    /// <summary>When the token stops being usable.</summary>
    public DateTimeOffset ExpiresAt { get; }
}
