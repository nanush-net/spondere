using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core.Persistence;

namespace Spondere.Server.Auth;

/// <summary>One user's stored record.</summary>
/// <remarks>
/// The id is a GUID minted at creation and never changes; email is the login identifier and username is the
/// display name, both editable without touching the id or anything stamped with it.
/// </remarks>
internal sealed class UserRecord
{
    /// <summary>Creates a user record.</summary>
    /// <param name="userId">The stable internal identifier.</param>
    /// <param name="username">The human-readable display name.</param>
    /// <param name="email">The login identifier.</param>
    /// <param name="passwordHash">The stored verifier string.</param>
    /// <param name="createdAt">When the record was created.</param>
    /// <param name="role">The user's role.</param>
    public UserRecord(
        Guid userId,
        string username,
        string email,
        string passwordHash,
        DateTimeOffset createdAt,
        string role)
    {
        UserId = userId;
        Username = username;
        Email = email;
        PasswordHash = passwordHash;
        CreatedAt = createdAt;
        Role = role;
    }

    /// <summary>The stable internal identifier.</summary>
    public Guid UserId { get; }

    /// <summary>The human-readable display name.</summary>
    public string Username { get; }

    /// <summary>The login identifier, unique across users.</summary>
    public string Email { get; }

    /// <summary>The stored password verifier string.</summary>
    public string PasswordHash { get; }

    /// <summary>When the record was created.</summary>
    public DateTimeOffset CreatedAt { get; }

    /// <summary>The user's role.</summary>
    public string Role { get; }
}

/// <summary>The user records, loaded once and persisted on change.</summary>
/// <remarks>
/// One file at the data root. The set is read at startup and held in memory; a write replaces the file atomically,
/// so a reader never sees a partial set.
/// </remarks>
internal sealed class UserStore
{
    private readonly string _usersFilePath;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly List<UserRecord> _users;

    private UserStore(string usersFilePath, List<UserRecord> users)
    {
        _usersFilePath = usersFilePath;
        _users = users;
    }

    /// <summary>Loads the user records from disk.</summary>
    /// <param name="usersFilePath">Path of the user file.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The loaded store. Empty when the file does not exist. Never null.</returns>
    /// <exception cref="JsonException">The file does not hold a user set.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal static async Task<UserStore> LoadAsync(string usersFilePath, CancellationToken cancellationToken)
    {
        if (!File.Exists(usersFilePath))
            return new UserStore(usersFilePath, []);

        string json = await File.ReadAllTextAsync(usersFilePath, cancellationToken);
        List<UserRecord> users = JsonSerializer.Deserialize<List<UserRecord>>(json, SpondereJson.Options) ?? [];

        return new UserStore(usersFilePath, users);
    }

    /// <summary>Reports whether any user exists.</summary>
    /// <returns>True when at least one user record is stored.</returns>
    internal bool HasUsers()
    {
        lock (_users)
            return _users.Count > 0;
    }

    /// <summary>Finds a user by login identifier.</summary>
    /// <param name="email">The email to look up.</param>
    /// <returns>The matching user, or null when no user has the email.</returns>
    internal UserRecord? FindByEmail(string email)
    {
        lock (_users)
        {
            return _users.FirstOrDefault(
                user => string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>Finds a user by id.</summary>
    /// <remarks>
    /// The id is what a request carries: an auth token resolves to a user id, and the record behind it is the
    /// authority for anything else about that user, its role included.
    /// </remarks>
    /// <param name="userId">The id to look up.</param>
    /// <returns>The matching user, or null when no user has the id.</returns>
    internal UserRecord? FindById(Guid userId)
    {
        lock (_users)
        {
            return _users.FirstOrDefault(user => user.UserId == userId);
        }
    }

    /// <summary>Adds the first user as the admin.</summary>
    /// <remarks>Onboarding is the only creation path, so the first record is the admin.</remarks>
    /// <param name="username">The display name.</param>
    /// <param name="email">The login identifier.</param>
    /// <param name="passwordHash">The stored verifier string.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The created user. Never null.</returns>
    /// <exception cref="InvalidOperationException">A user already exists. Onboarding creates the first user only.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal async Task<UserRecord> CreateFirstUserAsync(
        string username,
        string email,
        string passwordHash,
        CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            UserRecord user = new(
                Guid.NewGuid(),
                username,
                email,
                passwordHash,
                DateTimeOffset.UtcNow,
                "admin");

            List<UserRecord> snapshot;

            lock (_users)
            {
                if (_users.Count > 0)
                    throw new InvalidOperationException("A user already exists. Onboarding creates the first user only.");

                _users.Add(user);
                snapshot = [.. _users];
            }

            await PersistAsync(snapshot, cancellationToken);
            return user;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    private async Task PersistAsync(IReadOnlyList<UserRecord> users, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_usersFilePath)!);
        string json = JsonSerializer.Serialize(users, SpondereJson.Options);
        await AtomicWrite.WriteAllTextAsync(_usersFilePath, json, cancellationToken);
    }
}
