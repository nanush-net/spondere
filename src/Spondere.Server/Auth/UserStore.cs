using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core.Persistence;
using Spondere.Server.Stores;

namespace Spondere.Server.Auth;

/// <summary>One user as shown in listings. Carries no verifier.</summary>
internal sealed record UserSummary(Guid UserId, string Username, string Email, string Role, DateTimeOffset CreatedAt);

/// <summary>The outcome of a user removal.</summary>
internal enum UserRemovalResult
{
    /// <summary>The user was archived and the record deleted.</summary>
    Removed,

    /// <summary>No user has the requested id.</summary>
    NotFound,

    /// <summary>The requester asked to remove themselves.</summary>
    SelfRemovalRefused,

    /// <summary>The user is the last remaining admin.</summary>
    LastAdminRefused,
}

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
    private readonly ServerDataLayout _layout;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly List<UserRecord> _users;

    private UserStore(string usersFilePath, ServerDataLayout layout, List<UserRecord> users)
    {
        _usersFilePath = usersFilePath;
        _layout = layout;
        _users = users;
    }

    /// <summary>Loads the user records from disk.</summary>
    /// <param name="layout">The server's data layout, which owns the user paths.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The loaded store. Empty when the file does not exist. Never null.</returns>
    /// <exception cref="JsonException">The file does not hold a user set.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal static async Task<UserStore> LoadAsync(ServerDataLayout layout, CancellationToken cancellationToken)
    {
        string usersFilePath = layout.UsersFilePath;

        if (!File.Exists(usersFilePath))
            return new UserStore(usersFilePath, layout, []);

        string json = await File.ReadAllTextAsync(usersFilePath, cancellationToken);
        List<UserRecord> users = JsonSerializer.Deserialize<List<UserRecord>>(json, SpondereJson.Options) ?? [];

        return new UserStore(usersFilePath, layout, users);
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

    /// <summary>Reports whether the user holds the admin role.</summary>
    /// <param name="userId">The id to look up, as it arrives from a request. A malformed id reports false.</param>
    /// <returns>True when the user's record exists and names the admin role.</returns>
    internal bool IsAdmin(string userId)
        => Guid.TryParse(userId, out Guid id) && FindById(id)?.Role == UserRoles.Admin;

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
                UserRoles.Admin);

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

    /// <summary>Creates a user with an explicit role.</summary>
    /// <remarks>
    /// The email check sits inside the write gate so two concurrent creates cannot both pass it for the same
    /// address. The comparison ignores case.
    /// </remarks>
    /// <param name="username">The display name.</param>
    /// <param name="email">The login identifier. Must not match an existing user's email, ignoring case.</param>
    /// <param name="passwordHash">The stored verifier string.</param>
    /// <param name="role">The role to assign.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The created user. Never null.</returns>
    /// <exception cref="InvalidOperationException">A user already holds the email.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal async Task<UserRecord> CreateAsync(
        string username,
        string email,
        string passwordHash,
        string role,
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
                role);

            List<UserRecord> snapshot;

            lock (_users)
            {
                bool emailTaken = _users.Any(
                    existing => string.Equals(existing.Email, email, StringComparison.OrdinalIgnoreCase));

                if (emailTaken)
                    throw new InvalidOperationException("A user already holds that email.");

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

    /// <summary>Lists the users without their stored verifiers.</summary>
    /// <returns>One summary per user, ordered by creation time then id. Empty when no user exists. Never null.</returns>
    internal Task<IReadOnlyList<UserSummary>> ListAsync()
    {
        lock (_users)
        {
            List<UserSummary> summaries = _users
                .OrderBy(user => user.CreatedAt)
                .ThenBy(user => user.UserId)
                .Select(user => new UserSummary(user.UserId, user.Username, user.Email, user.Role, user.CreatedAt))
                .ToList();

            return Task.FromResult<IReadOnlyList<UserSummary>>(summaries);
        }
    }

    /// <summary>Archives the user's directory, revokes the user's tokens, then deletes the record.</summary>
    /// <remarks>
    /// The three steps run inside one write gate, in this order: archive, revoke, record delete. If the revocation
    /// callback throws, the record is left in place and the data is already archived; re-running the removal skips
    /// the archive (the source is gone) and retries the revocation, so the operation converges. A missing source
    /// directory is treated as already archived. A destination collision is resolved by suffixing the user id with
    /// a timestamp. Self-removal and the removal of the last admin are refused before any side effect happens.
    /// </remarks>
    /// <param name="userId">The user to remove.</param>
    /// <param name="requestedByUserId">The user asking for the removal. Compared against <paramref name="userId"/>.</param>
    /// <param name="revokeTokensAsync">Revokes the user's issued tokens. Runs after the archive, before the record delete.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The outcome of the removal.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal async Task<UserRemovalResult> RemoveAsync(
        Guid userId,
        Guid requestedByUserId,
        Func<Guid, CancellationToken, Task> revokeTokensAsync,
        CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            lock (_users)
            {
                UserRecord? target = _users.FirstOrDefault(user => user.UserId == userId);

                if (target is null)
                    return UserRemovalResult.NotFound;

                if (userId == requestedByUserId)
                    return UserRemovalResult.SelfRemovalRefused;

                bool targetIsLastAdmin = string.Equals(target.Role, UserRoles.Admin, StringComparison.OrdinalIgnoreCase)
                    && _users.Count(user => string.Equals(user.Role, UserRoles.Admin, StringComparison.OrdinalIgnoreCase)) == 1;

                if (targetIsLastAdmin)
                    return UserRemovalResult.LastAdminRefused;
            }

            ArchiveUserDirectory(userId);

            await revokeTokensAsync(userId, cancellationToken);

            List<UserRecord> snapshot;
            lock (_users)
            {
                _users.RemoveAll(user => user.UserId == userId);
                snapshot = [.. _users];
            }

            await PersistAsync(snapshot, cancellationToken);
            return UserRemovalResult.Removed;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Replaces the stored verifier for a user.</summary>
    /// <remarks>The write replaces the file atomically, the same as every other write to the store.</remarks>
    /// <param name="userId">The user whose verifier is replaced.</param>
    /// <param name="passwordHash">The new verifier string.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>True when the user exists; false otherwise.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal async Task<bool> UpdatePasswordHashAsync(
        Guid userId,
        string passwordHash,
        CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            List<UserRecord> snapshot;

            lock (_users)
            {
                int index = _users.FindIndex(user => user.UserId == userId);

                if (index < 0)
                    return false;

                UserRecord current = _users[index];
                _users[index] = new UserRecord(
                    current.UserId,
                    current.Username,
                    current.Email,
                    passwordHash,
                    current.CreatedAt,
                    current.Role);
                snapshot = [.. _users];
            }

            await PersistAsync(snapshot, cancellationToken);
            return true;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Replaces the display name and email of a user.</summary>
    /// <remarks>
    /// The email uniqueness check sits inside the write gate and ignores case. The user id does not change.
    /// </remarks>
    /// <param name="userId">The user to update.</param>
    /// <param name="username">The new display name.</param>
    /// <param name="email">The new login identifier. Must not match another user's email, ignoring case.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The updated user, or null when no user has <paramref name="userId"/>.</returns>
    /// <exception cref="InvalidOperationException">Another user already holds the email.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal async Task<UserRecord?> UpdateProfileAsync(
        Guid userId,
        string username,
        string email,
        CancellationToken cancellationToken)
    {
        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            UserRecord updated;
            List<UserRecord> snapshot;

            lock (_users)
            {
                int index = _users.FindIndex(user => user.UserId == userId);

                if (index < 0)
                    return null;

                bool emailTaken = _users.Any(
                    user => user.UserId != userId
                        && string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase));

                if (emailTaken)
                    throw new InvalidOperationException("A user already holds that email.");

                UserRecord current = _users[index];
                updated = new UserRecord(
                    current.UserId,
                    username,
                    email,
                    current.PasswordHash,
                    current.CreatedAt,
                    current.Role);
                _users[index] = updated;
                snapshot = [.. _users];
            }

            await PersistAsync(snapshot, cancellationToken);
            return updated;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Moves the user's live directory into the archive mirror.</summary>
    /// <remarks>
    /// A missing source directory is treated as already archived. A destination that exists is left alone and the
    /// archived directory is written next to it under a timestamped name. The archive lives under the same root as
    /// the live tree, so the move stays on one volume.
    /// </remarks>
    /// <param name="userId">The user whose directory is archived.</param>
    private void ArchiveUserDirectory(Guid userId)
    {
        string id = userId.ToString();
        string source = _layout.UserRoot(id);

        if (!Directory.Exists(source))
            return;

        string archiveRoot = Path.GetDirectoryName(_layout.ArchiveUserRoot(id))!;
        string destination = Path.Combine(archiveRoot, id);

        if (Directory.Exists(destination))
            destination = Path.Combine(archiveRoot, $"{id}-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}");

        Directory.CreateDirectory(archiveRoot);
        Directory.Move(source, destination);
    }

    private async Task PersistAsync(IReadOnlyList<UserRecord> users, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_usersFilePath)!);
        string json = JsonSerializer.Serialize(users, SpondereJson.Options);
        await AtomicWrite.WriteAllTextAsync(_usersFilePath, json, cancellationToken);
    }
}
