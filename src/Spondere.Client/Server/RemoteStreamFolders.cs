using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core.Entities;

namespace Spondere.Client.Server;

/// <summary>Reaches the server's folder routes from the client.</summary>
/// <remarks>Covers the operations that touch more than one entity server-side. The registry add and remove run as client-side read-modify-write on the instance and do not come through here.</remarks>
internal sealed class RemoteStreamFolders
{
    private readonly ServerTransport _transport;

    internal RemoteStreamFolders(ServerTransport transport)
    {
        _transport = transport;
    }

    /// <summary>Sets a stream's folder, or clears it.</summary>
    /// <remarks>The server refuses a folder that names nothing in the owning instance's registry.</remarks>
    /// <param name="eventStreamId">Id of the stream to update.</param>
    /// <param name="folder">The folder to file the stream under, or null to clear it.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The updated stream, or null when the stream does not exist.</returns>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status other than not found, including a folder the instance's registry does not name.</exception>
    internal async Task<EventStream?> SetStreamFolderAsync(string eventStreamId, string? folder, CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(new { folder }, SpondereJson.Options);
        string? response = await _transport.TryPostAsync($"/streams/{eventStreamId}/folder", body, cancellationToken);

        if (response is null)
            return null;

        return JsonSerializer.Deserialize<EventStream>(response, SpondereJson.Options);
    }

    /// <summary>Renames a folder in an instance's registry and rewrites every stream filed under it.</summary>
    /// <param name="instanceId">Id of the instance whose registry holds the folder.</param>
    /// <param name="from">The current folder name.</param>
    /// <param name="to">The new folder name.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The updated instance, or null when neither the old nor the new name is in the registry.</returns>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status other than not found, including an invalid new name.</exception>
    internal async Task<Instance?> RenameFolderAsync(string instanceId, string from, string to, CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(new { from, to }, SpondereJson.Options);
        string? response = await _transport.TryPostAsync($"/instances/{instanceId}/folders/rename", body, cancellationToken);

        if (response is null)
            return null;

        return JsonSerializer.Deserialize<Instance>(response, SpondereJson.Options);
    }
}
