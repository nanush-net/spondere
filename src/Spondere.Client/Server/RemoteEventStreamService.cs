using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core;
using Spondere.Core.Entities;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Client.Server;

/// <summary>Reaches the server's event stream service from the client.</summary>
/// <remarks>
/// Covers stream creation, which is a compound act on the server, along with metadata read and list. The append
/// and read paths go through the remote event stream store over the shared transport.
/// </remarks>
internal sealed class RemoteEventStreamService
{
    private readonly ServerTransport _transport;

    internal RemoteEventStreamService(ServerTransport transport)
    {
        _transport = transport;
    }

    /// <summary>Creates a stream.</summary>
    /// <remarks>The server mints the id, persists the metadata entity, initializes the tape, and writes the stream-created event.</remarks>
    /// <param name="name">The stream's display name.</param>
    /// <param name="instanceRef">Id of the instance the stream relates to.</param>
    /// <param name="projectRef">Id of the project the stream belongs to.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The created stream. Never null.</returns>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status, as a reference naming no existing entity does.</exception>
    internal async Task<EventStream> CreateAsync(
        string name,
        string instanceRef,
        string projectRef,
        CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(
            new { name, instance_ref = instanceRef, project_ref = projectRef },
            SpondereJson.Options);

        string response = await _transport.PostAsync("/streams", body, cancellationToken);
        return Deserialize<EventStream>(response);
    }

    /// <summary>Lists streams, optionally filtered by instance and project.</summary>
    /// <param name="instanceRef">Instance reference to filter by, or null to leave it unfiltered.</param>
    /// <param name="projectRef">Project reference to filter by, or null to leave it unfiltered.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The matching streams. Empty when none match. Never null.</returns>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status.</exception>
    internal async Task<IReadOnlyList<EventStream>> ListAsync(
        string? instanceRef,
        string? projectRef,
        CancellationToken cancellationToken)
    {
        List<string> predicates = new();

        if (instanceRef is not null)
            predicates.Add($"instance_ref={Uri.EscapeDataString(instanceRef)}");

        if (projectRef is not null)
            predicates.Add($"project_ref={Uri.EscapeDataString(projectRef)}");

        string path = predicates.Count > 0 ? $"/streams?{string.Join("&", predicates)}" : "/streams";

        string response = await _transport.GetAsync(path, cancellationToken);
        return Deserialize<List<EventStream>>(response);
    }

    /// <summary>Renames a stream.</summary>
    /// <remarks>The server mutates the metadata entity and preserves the instance reference.</remarks>
    /// <param name="eventStreamId">Id of the stream to rename.</param>
    /// <param name="name">The new display name.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The renamed stream, or null when the stream does not exist.</returns>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status other than not found.</exception>
    internal async Task<EventStream?> RenameAsync(string eventStreamId, string name, CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(new { name }, SpondereJson.Options);
        string? response = await _transport.TryPostAsync($"/streams/{eventStreamId}/rename", body, cancellationToken);

        if (response is null)
            return null;

        return JsonSerializer.Deserialize<EventStream>(response, SpondereJson.Options);
    }

    /// <summary>Saves a stream's pane arrangement.</summary>
    /// <remarks>The server mutates the metadata entity and preserves its other fields.</remarks>
    /// <param name="eventStreamId">Id of the stream to update.</param>
    /// <param name="paneLayout">The arrangement as an opaque JSON string, or null to clear it.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The updated stream, or null when the stream does not exist.</returns>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status other than not found.</exception>
    internal async Task<EventStream?> UpdatePaneLayoutAsync(
        string eventStreamId,
        string? paneLayout,
        CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(new { pane_layout = paneLayout }, SpondereJson.Options);
        string? response = await _transport.TryPostAsync($"/streams/{eventStreamId}/layout", body, cancellationToken);

        if (response is null)
            return null;

        return JsonSerializer.Deserialize<EventStream>(response, SpondereJson.Options);
    }

    /// <summary>Sets a stream's unread flag.</summary>
    /// <remarks>The server mutates the metadata entity and preserves its other fields.</remarks>
    /// <param name="eventStreamId">Id of the stream to update.</param>
    /// <param name="unread">The flag to set.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The updated stream, or null when the stream does not exist.</returns>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status other than not found.</exception>
    internal async Task<EventStream?> SetUnreadAsync(
        string eventStreamId,
        bool unread,
        CancellationToken cancellationToken)
    {
        string body = JsonSerializer.Serialize(new { unread }, SpondereJson.Options);
        string? response = await _transport.TryPostAsync($"/streams/{eventStreamId}/unread", body, cancellationToken);

        if (response is null)
            return null;

        return JsonSerializer.Deserialize<EventStream>(response, SpondereJson.Options);
    }

    /// <summary>Reads a stream's metadata.</summary>
    /// <param name="eventStreamId">Id of the stream to read.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The stream, or null when it does not exist.</returns>
    /// <exception cref="System.Net.Http.HttpRequestException">The response reports a failure status other than not found.</exception>
    internal async Task<EventStream?> ReadAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        string? response = await _transport.TryGetAsync($"/streams/{eventStreamId}", cancellationToken);

        if (response is null)
            return null;

        return JsonSerializer.Deserialize<EventStream>(response, SpondereJson.Options);
    }

    /// <summary>Archives a stream's metadata entity and its tape.</summary>
    /// <param name="eventStreamId">Id of the stream to archive.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>True when the entity was archived; false when it did not exist.</returns>
    internal Task<bool> ArchiveAsync(string eventStreamId, CancellationToken cancellationToken)
        => _transport.DeleteAsync($"/streams/{eventStreamId}", cancellationToken);

    /// <summary>Archives a project and everything that depends on it.</summary>
    /// <remarks>The server cascades: its streams, their tapes, and the content only they reference.</remarks>
    /// <param name="projectId">Id of the project to archive.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>True when the project was archived; false when it did not exist.</returns>
    internal Task<bool> ArchiveProjectAsync(string projectId, CancellationToken cancellationToken)
        => _transport.DeleteAsync($"/projects/{projectId}", cancellationToken);

    /// <summary>Deserializes a response body, refusing a body that carries no value.</summary>
    /// <remarks>
    /// The server answers a successful request with a body, so a body that does not deserialize is a defect on the
    /// wire rather than an expected outcome. It is reported here instead of surfacing later as a null reference.
    /// </remarks>
    /// <typeparam name="T">The type to read.</typeparam>
    /// <param name="json">The response body.</param>
    /// <returns>The deserialized value. Never null.</returns>
    /// <exception cref="InvalidOperationException">The body carries no value of the expected type.</exception>
    private static T Deserialize<T>(string json)
        => JsonSerializer.Deserialize<T>(json, SpondereJson.Options)
           ?? throw new InvalidOperationException($"The server returned no {typeof(T).Name}.");
}
