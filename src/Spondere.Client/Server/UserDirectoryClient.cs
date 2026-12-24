namespace Spondere.Client.Server;

/// <summary>Reads display names for user ids from the server.</summary>
/// <remarks>
/// Shared entities travel with their owner's id. The browser labels them with the owner's display name, which this
/// directory returns; it carries no email, role, or other profile data. Missing ids are simply absent from the
/// result, and callers render the entity without a name.
/// </remarks>
public sealed class UserDirectoryClient
{
    private readonly ServerTransport _transport;

    internal UserDirectoryClient(ServerTransport transport)
    {
        _transport = transport;
    }

    /// <summary>Reads the display names for the given user ids.</summary>
    /// <param name="ids">The user ids to resolve. Ids that do not parse, or match no user, are omitted.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A map from user id to display name. May be empty; never null.</returns>
    /// <exception cref="HttpRequestException">The response reports a failure status.</exception>
    internal async Task<IReadOnlyDictionary<string, string>> GetDisplayNamesAsync(
        IReadOnlyCollection<string> ids,
        CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return new Dictionary<string, string>(StringComparer.Ordinal);

        string body = await _transport.GetAsync($"/users/names?ids={string.Join(",", ids)}", cancellationToken);

        List<UserNameEntry>? entries = ReplyJson.Read<List<UserNameEntry>>(body);
        Dictionary<string, string> names = new(StringComparer.Ordinal);
        if (entries is null)
            return names;

        foreach (UserNameEntry entry in entries)
            names[entry.UserId] = entry.Username;

        return names;
    }

    /// <summary>One directory entry as the server writes it.</summary>
    /// <param name="UserId">The user id the caller asked about.</param>
    /// <param name="Username">The display name.</param>
    internal sealed record UserNameEntry(string UserId, string Username);
}
