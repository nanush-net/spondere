using Spondere.Core;
using Spondere.Abstractions.Events;
using Spondere.Core.Entities;
using Spondere.Core.Events;
using Spondere.Core.Persistence;
using Spondere.Server.Auth;
using Spondere.Server.Stores;

namespace Spondere.Server.Endpoints;

/// <summary>The HTTP endpoints that serve event streams and their folders.</summary>
/// <remarks>
/// Stream creation is a compound act, so it does not follow the generic entity store route pattern. Append
/// and read delegate to the event stream service, which holds the stream's tape store. The folder routes
/// delegate to the stream folder service, which owns the instance's folder registry.
/// Every request is scoped to the user the request's auth token names.
/// </remarks>
internal static class EventStreamEndpoints
{
    /// <summary>Maps the event stream endpoints.</summary>
    /// <param name="app">The application to map onto.</param>
    /// <param name="service">The service that owns event stream lifecycle.</param>
    /// <param name="users">The user records, the authority for the admin role.</param>
    internal static void MapEventStreamEndpoints(this WebApplication app, EventStreamService service, UserStore users)
    {
        app.MapPost("/streams", CreateAsync);
        app.MapPost("/instances/{instanceId}/folders/rename", RenameFolderAsync);
        app.MapGet("/streams", ListAsync);
        app.MapGet("/streams/{eventStreamId}", ReadAsync);
        app.MapPost("/streams/{eventStreamId}/rename", RenameAsync);
        app.MapPost("/streams/{eventStreamId}/layout", UpdateLayoutAsync);
        app.MapPost("/streams/{eventStreamId}/unread", SetUnreadAsync);
        app.MapPost("/streams/{eventStreamId}/folder", SetFolderAsync);
        app.MapPost("/streams/{eventStreamId}/append", AppendAsync);
        app.MapGet("/streams/{eventStreamId}/read-after/{seq}", ReadAfterAsync);
        app.MapGet("/streams/{eventStreamId}/read-all", ReadAllAsync);
        app.MapGet("/streams/{eventStreamId}/read-last", ReadLastAsync);
        app.MapDelete("/streams/{eventStreamId}", ArchiveAsync);
    }

    private static async Task<IResult> CreateAsync(
        CreateStreamRequest request,
        EventStreamService service,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = AuthTokenValidator.UserIdOf(context);
        EventStream eventStream = await service.CreateAsync(
            userId, request.Name, request.InstanceRef, request.ProjectRef, cancellationToken);

        return Results.Json(eventStream);
    }

    private static async Task<IResult> ListAsync(
        EventStreamService service,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = AuthTokenValidator.UserIdOf(context);
        EntityStoreFilter? filter = BuildFilter(context);
        IReadOnlyList<EventStream> eventStreams = await service.ListAsync(userId, filter, cancellationToken);
        return Results.Json(eventStreams);
    }

    private static async Task<IResult> ReadAsync(
        string eventStreamId,
        EventStreamService service,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = AuthTokenValidator.UserIdOf(context);
        EventStream? eventStream = await service.ReadAsync(userId, eventStreamId, cancellationToken);
        return eventStream is not null ? Results.Json(eventStream) : Results.NotFound();
    }

    private static async Task<IResult> RenameAsync(
        string eventStreamId,
        RenameStreamRequest request,
        EventStreamService service,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = AuthTokenValidator.UserIdOf(context);
        EventStream? renamed = await service.RenameAsync(userId, eventStreamId, request.Name, cancellationToken);
        return renamed is not null ? Results.Json(renamed) : Results.NotFound();
    }

    private static async Task<IResult> UpdateLayoutAsync(
        string eventStreamId,
        UpdateLayoutRequest request,
        EventStreamService service,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = AuthTokenValidator.UserIdOf(context);
        EventStream? updated = await service.UpdatePaneLayoutAsync(
            userId, eventStreamId, request.PaneLayout, cancellationToken);
        return updated is not null ? Results.Json(updated) : Results.NotFound();
    }

    private static async Task<IResult> RenameFolderAsync(
        string instanceId,
        RenameFolderRequest request,
        StreamFolderService folders,
        UserStore users,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = AuthTokenValidator.UserIdOf(context);
        bool isAdmin = users.IsAdmin(userId);

        try
        {
            FolderRenameResult result = await folders.RenameAsync(userId, instanceId, request.From, request.To, isAdmin, cancellationToken);
            return result.Outcome switch
            {
                FolderRenameOutcome.Renamed => Results.Json(result.Instance),
                FolderRenameOutcome.InvalidName => Results.BadRequest(),
                _ => Results.NotFound(),
            };
        }
        catch (SharedEntityForbiddenException ex)
        {
            return Results.Json(new SharedEndpoints.SharedError(ex.Message), statusCode: StatusCodes.Status403Forbidden);
        }
    }

    private static async Task<IResult> SetUnreadAsync(
        string eventStreamId,
        SetUnreadRequest request,
        EventStreamService service,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = AuthTokenValidator.UserIdOf(context);
        EventStream? updated = await service.SetUnreadAsync(userId, eventStreamId, request.Unread, cancellationToken);
        return updated is not null ? Results.Json(updated) : Results.NotFound();
    }

    private static async Task<IResult> SetFolderAsync(
        string eventStreamId,
        SetFolderRequest request,
        EventStreamService service,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = AuthTokenValidator.UserIdOf(context);
        SetFolderResult result = await service.SetFolderAsync(userId, eventStreamId, request.Folder, cancellationToken);
        return result.Outcome switch
        {
            SetFolderOutcome.Updated => Results.Json(result.Stream),
            SetFolderOutcome.UnknownFolder => Results.BadRequest(),
            _ => Results.NotFound(),
        };
    }

    private static async Task<IResult> AppendAsync(
        string eventStreamId,
        EventEnvelope envelope,
        EventStreamService service,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = AuthTokenValidator.UserIdOf(context);
        EventEnvelope persisted = await service.AppendAsync(userId, eventStreamId, envelope, cancellationToken);
        return Results.Json(persisted);
    }

    private static async Task<IResult> ReadAfterAsync(
        string eventStreamId,
        long seq,
        EventStreamService service,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = AuthTokenValidator.UserIdOf(context);
        IReadOnlyList<string> lines = await service.ReadAfterAsync(userId, eventStreamId, seq, cancellationToken);
        return Results.Json(lines);
    }

    private static async Task<IResult> ReadAllAsync(
        string eventStreamId,
        EventStreamService service,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = AuthTokenValidator.UserIdOf(context);
        IReadOnlyList<string> lines = await service.ReadAllAsync(userId, eventStreamId, cancellationToken);
        return Results.Json(lines);
    }

    private static async Task<IResult> ReadLastAsync(
        string eventStreamId,
        EventStreamService service,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = AuthTokenValidator.UserIdOf(context);
        string? line = await service.ReadLastAsync(userId, eventStreamId, cancellationToken);
        return Results.Json(line);
    }

    private static async Task<IResult> ArchiveAsync(
        string eventStreamId,
        EventStreamService service,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        string userId = AuthTokenValidator.UserIdOf(context);
        bool archived = await service.ArchiveAsync(userId, eventStreamId, cancellationToken);
        return archived ? Results.Ok() : Results.NotFound();
    }

    private static EntityStoreFilter? BuildFilter(HttpContext context)
    {
        if (context.Request.Query.Count == 0)
            return null;

        Dictionary<string, string> predicates = new();

        foreach (string key in context.Request.Query.Keys)
        {
            string? value = context.Request.Query[key];
            if (!string.IsNullOrEmpty(value))
                predicates[key] = value!;
        }

        return predicates.Count > 0 ? new EntityStoreFilter(predicates) : null;
    }

    /// <summary>The request body for stream creation.</summary>
    /// <remarks>Only the name and the two references are caller-supplied; the service mints the id.</remarks>
    private sealed class CreateStreamRequest
    {
        /// <summary>The stream's display name.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Id of the instance the stream relates to.</summary>
        public string InstanceRef { get; set; } = string.Empty;

        /// <summary>Id of the project the stream belongs to.</summary>
        public string ProjectRef { get; set; } = string.Empty;
    }

    /// <summary>The request body for stream rename.</summary>
    /// <remarks>Only the new name is caller-supplied; the service preserves the entity's other fields.</remarks>
    private sealed class RenameStreamRequest
    {
        /// <summary>The stream's new display name.</summary>
        public string Name { get; set; } = string.Empty;
    }

    /// <summary>The request body for a folder rename.</summary>
    /// <remarks>Both names are caller-supplied; the service validates the new one.</remarks>
    private sealed class RenameFolderRequest
    {
        /// <summary>The current folder name, as it appears in the registry.</summary>
        public string From { get; set; } = string.Empty;

        /// <summary>The new folder name.</summary>
        public string To { get; set; } = string.Empty;
    }

    /// <summary>The request body for setting a stream's unread flag.</summary>
    /// <remarks>Only the flag is caller-supplied; the service preserves the entity's other fields.</remarks>
    private sealed class SetUnreadRequest
    {
        /// <summary>The flag to set.</summary>
        public bool Unread { get; set; }
    }

    /// <summary>The request body for setting a stream's folder.</summary>
    /// <remarks>Only the folder is caller-supplied; null clears it. The service preserves the entity's other fields.</remarks>
    private sealed class SetFolderRequest
    {
        /// <summary>The folder to file the stream under, or null to clear it.</summary>
        public string? Folder { get; set; }
    }

    /// <summary>The request body for saving a stream's pane arrangement.</summary>
    /// <remarks>Only the layout is caller-supplied; the service preserves the entity's other fields.</remarks>
    private sealed class UpdateLayoutRequest
    {
        /// <summary>The arrangement as an opaque JSON string, or null to clear it.</summary>
        public string? PaneLayout { get; set; }
    }
}
