using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Spondere.Core.Persistence;

namespace Spondere.Server.Auth;

/// <summary>Issues and consumes the one-time tokens that authorise a new client to enrol.</summary>
/// <remarks>
/// A pairing token is the opposite of an auth token: an auth token proves a client is already authorised and lives
/// until revoked, while a pairing token proves an admin authorised a new client and dies on first use.
/// <para>
/// Only the secret's hash is stored, so the file cannot be used to enrol. The fingerprint is stored in the clear
/// because it is public - it travels in every handshake the server makes - and it is what the client checks to know
/// it reached the right server.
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

    /// <summary>Issues a pairing token for a server address and certificate.</summary>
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
                fingerprint,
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
    /// </remarks>
    /// <param name="secret">The secret the client presented.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The fingerprint the token was issued for, or null when it was unknown, expired, or already used.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal async Task<string?> ConsumeAsync(string secret, CancellationToken cancellationToken)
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
                    return null;

                _entriesById.Remove(entry.TokenId);
                snapshot = [.. _entriesById.Values];
            }

            await PersistAsync(snapshot, cancellationToken);

            return entry.ExpiresAt > DateTimeOffset.UtcNow ? entry.Fingerprint : null;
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

/// <summary>One issued pairing token, stored as its secret's hash.</summary>
internal sealed class PairingTokenEntry
{
    /// <summary>Creates a pairing token entry.</summary>
    /// <param name="tokenId">The entry's own id.</param>
    /// <param name="secretHash">The hash of the secret the token carries.</param>
    /// <param name="fingerprint">The fingerprint the token was issued for.</param>
    /// <param name="createdAt">When the token was issued.</param>
    /// <param name="expiresAt">When the token stops being usable.</param>
    public PairingTokenEntry(
        string tokenId,
        string secretHash,
        string fingerprint,
        DateTimeOffset createdAt,
        DateTimeOffset expiresAt)
    {
        TokenId = tokenId;
        SecretHash = secretHash;
        Fingerprint = fingerprint;
        CreatedAt = createdAt;
        ExpiresAt = expiresAt;
    }

    /// <summary>The entry's own id.</summary>
    public string TokenId { get; }

    /// <summary>The hash of the secret the token carries.</summary>
    public string SecretHash { get; }

    /// <summary>The fingerprint the token was issued for.</summary>
    public string Fingerprint { get; }

    /// <summary>When the token was issued.</summary>
    public DateTimeOffset CreatedAt { get; }

    /// <summary>When the token stops being usable.</summary>
    public DateTimeOffset ExpiresAt { get; }
}
