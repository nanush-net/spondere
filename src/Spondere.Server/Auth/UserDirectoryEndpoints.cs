namespace Spondere.Server.Auth;

/// <summary>The display-name directory: who owns a shared entity.</summary>
/// <remarks>
/// A shared entity is visible to every signed-in user of this server, so the client needs a way to label
/// its owner. This route returns display names only; no email, role, or id other than the requested ones.
/// The self-service routes under /auth never name another user; this route is the deliberate, narrow
/// exception - it names other users, and only by the names they chose to share.
/// <para>
/// Ids that do not parse, or match no user, are omitted from the response. The caller treats a missing name
/// as "unknown" and shows the entity without a name.
/// </para>
/// </remarks>
internal static class UserDirectoryEndpoints
{
    /// <summary>Maps the directory routes.</summary>
    /// <param name="app">The application to map onto.</param>
    /// <param name="users">The user records.</param>
    internal static void MapUserDirectoryEndpoints(this WebApplication app, UserStore users)
    {
        app.MapGet("/users/names", (string? ids) => Names(ids, users));
    }

    /// <summary>Returns display names for the requested user ids.</summary>
    /// <param name="ids">Comma-separated user ids. At most 200 per call.</param>
    /// <param name="users">The user records.</param>
    private static IResult Names(string? ids, UserStore users)
    {
        if (string.IsNullOrWhiteSpace(ids))
            return Results.Json(Array.Empty<UserNameEntry>());

        string[] parts = ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length > MaxIds)
            return Results.Json(new RefusedBody($"At most {MaxIds} ids per call."), statusCode: StatusCodes.Status400BadRequest);

        List<UserNameEntry> entries = new();
        HashSet<Guid> seen = new();
        foreach (string part in parts)
        {
            if (!Guid.TryParse(part, out Guid id) || !seen.Add(id))
                continue;

            UserRecord? record = users.FindById(id);
            if (record is not null)
                entries.Add(new UserNameEntry(record.UserId, record.Username));
        }

        return Results.Json(entries);
    }

    private const int MaxIds = 200;

    /// <summary>One user's display name.</summary>
    /// <param name="UserId">The user id the caller asked about.</param>
    /// <param name="Username">The display name the user chose.</param>
    internal sealed record UserNameEntry(Guid UserId, string Username);

    /// <summary>The refusal shape for a badly formed request.</summary>
    internal sealed record RefusedBody(string Error);
}
