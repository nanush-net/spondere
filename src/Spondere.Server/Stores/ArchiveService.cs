using System.Text.Json;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>Owns archive semantics: what moves, in what order, and what stays.</summary>
/// <remarks>
/// Spondere archives and never deletes. Every former delete path moves its files to a mirror of the live
/// structure, so the archive is browsable with ordinary tools and a restore is a move back.
/// <para>
/// The cascade order for a project is tape, then stream entity, then project entity, then the content no live
/// stream still references. Moving the dependents first means an interrupted cascade leaves the project in place
/// with some of its streams already archived, which a repeat archive completes; the reverse order would orphan
/// streams under a project that no longer exists.
/// </para>
/// <para>
/// A restore mirrors the archive: content comes back first, then the streams and their tapes, then the project.
/// Content first means a restored tape never points at content that is still archived.
/// </para>
/// </remarks>
internal sealed class ArchiveService
{
    private readonly StoreRegistry _storeRegistry;
    private readonly ServerDataLayout _layout;
    private readonly EventStreamService _eventStreamService;
    private readonly ILogger<ArchiveService> _logger;

    internal ArchiveService(
        StoreRegistry storeRegistry,
        ServerDataLayout layout,
        EventStreamService eventStreamService,
        ILogger<ArchiveService> logger)
    {
        _storeRegistry = storeRegistry;
        _layout = layout;
        _eventStreamService = eventStreamService;
        _logger = logger;
    }

    /// <summary>Archives a project and everything that depends on it.</summary>
    /// <param name="userId">Id of the user the project belongs to.</param>
    /// <param name="projectId">Id of the project to archive.</param>
    /// <param name="cancellationToken">Cancels the moves.</param>
    /// <returns>True when the project was archived; false when it did not exist.</returns>
    internal async ValueTask<bool> ArchiveProjectAsync(
        string userId,
        string projectId,
        CancellationToken cancellationToken)
    {
        IEntityStore<Project> projectStore = _storeRegistry.GetProjectStore(userId);
        Project? project = await projectStore.ReadAsync(projectId, cancellationToken);

        if (project is null)
            return false;

        EntityStoreFilter filter = new(new Dictionary<string, string> { ["project_ref"] = projectId });
        IReadOnlyList<EventStream> streams = await _storeRegistry.GetEventStreamStore(userId)
            .ListAsync(filter, cancellationToken);

        List<string> streamIds = streams.Select(stream => stream.Id).ToList();
        List<string> contentRefs = await CollectContentRefsAsync(userId, streamIds, cancellationToken);

        foreach (EventStream stream in streams)
            await _eventStreamService.ArchiveAsync(userId, stream.Id, cancellationToken);

        await projectStore.DeleteAsync(projectId, cancellationToken);
        await MoveUnsharedContentAsync(userId, contentRefs, streamIds, cancellationToken);

        _logger.LogInformation(
            "Archived project {ProjectId} with {StreamCount} streams for user {UserId}",
            projectId,
            streamIds.Count,
            userId);

        return true;
    }

    /// <summary>Restores a project, its streams, their tapes, and their content.</summary>
    /// <remarks>
    /// The restore mirrors the archive cascade: content first, then the streams and their tapes, then the project
    /// entity last. An interrupted restore therefore leaves a project that is still archived and can be restored
    /// again, and a restored tape never points at content that is still in the archive.
    /// </remarks>
    /// <param name="userId">Id of the user the project belongs to.</param>
    /// <param name="projectId">Id of the project to restore.</param>
    /// <param name="cancellationToken">Cancels the moves.</param>
    /// <returns>True when the project was restored; false when the archive held none.</returns>
    internal async ValueTask<bool> RestoreProjectAsync(
        string userId,
        string projectId,
        CancellationToken cancellationToken)
    {
        string archivedProjectPath = Path.Combine(_layout.ArchiveProjectsRoot(userId), $"{projectId}.json");

        if (!File.Exists(archivedProjectPath))
            return false;

        IReadOnlyList<EventStream> streams = await ReadArchivedStreamsAsync(userId, projectId, cancellationToken);

        await RestoreContentAsync(userId, streams, cancellationToken);
        await RestoreStreamsAsync(userId, streams, cancellationToken);

        await FileMover.MoveAsync(
            archivedProjectPath,
            Path.Combine(_layout.ProjectsRoot(userId), $"{projectId}.json"),
            cancellationToken);

        _logger.LogInformation(
            "Restored project {ProjectId} with {StreamCount} streams for user {UserId}",
            projectId,
            streams.Count,
            userId);

        return true;
    }

    /// <summary>Reads every content ref the given streams' live tapes carry.</summary>
    /// <param name="userId">Id of the user the streams belong to.</param>
    /// <param name="streamIds">Ids of the streams to scan.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>The distinct content refs found. Empty when none. Never null.</returns>
    private async Task<List<string>> CollectContentRefsAsync(
        string userId,
        IReadOnlyList<string> streamIds,
        CancellationToken cancellationToken)
    {
        HashSet<string> contentRefs = new(StringComparer.Ordinal);

        foreach (string streamId in streamIds)
        {
            string tapePath = Path.Combine(_layout.EventStreamTapesRoot(userId), $"{streamId}.jsonl");
            IReadOnlyList<string> refs = await ContentDeduction.GetRefsInTapeAsync(tapePath, cancellationToken);
            contentRefs.UnionWith(refs);
        }

        return [.. contentRefs];
    }

    /// <summary>Moves the content no live stream references into the archive mirror.</summary>
    /// <param name="userId">Id of the user the content belongs to.</param>
    /// <param name="contentRefs">Candidate content refs.</param>
    /// <param name="archivedStreamIds">Ids of the streams that were archived.</param>
    /// <param name="cancellationToken">Cancels the moves.</param>
    private async Task MoveUnsharedContentAsync(
        string userId,
        IReadOnlyList<string> contentRefs,
        IReadOnlyList<string> archivedStreamIds,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<string> unshared = await ContentDeduction.GetOrphanedRefsAsync(
            _layout.EventStreamTapesRoot(userId), contentRefs, archivedStreamIds, cancellationToken);

        foreach (string contentRef in unshared)
        {
            await MoveIfPresentAsync(
                Path.Combine(_layout.ContentRoot(userId), contentRef),
                Path.Combine(_layout.ArchiveContentRoot(userId), contentRef),
                cancellationToken);
        }
    }

    /// <summary>Moves archived content back for the streams a restored project owns.</summary>
    /// <remarks>
    /// A ref whose file is already live is left alone: content is content-addressed, so a live file with the same
    /// ref is the same bytes and needs no second copy.
    /// </remarks>
    /// <param name="userId">Id of the user the content belongs to.</param>
    /// <param name="streams">The streams being restored.</param>
    /// <param name="cancellationToken">Cancels the moves.</param>
    private async Task RestoreContentAsync(
        string userId,
        IReadOnlyList<EventStream> streams,
        CancellationToken cancellationToken)
    {
        string archivedTapesRoot = _layout.ArchiveEventStreamTapesRoot(userId);
        HashSet<string> contentRefs = new(StringComparer.Ordinal);

        foreach (EventStream stream in streams)
        {
            string archivedTapePath = Path.Combine(archivedTapesRoot, $"{stream.Id}.jsonl");
            IReadOnlyList<string> refs = await ContentDeduction.GetRefsInTapeAsync(archivedTapePath, cancellationToken);
            contentRefs.UnionWith(refs);
        }

        foreach (string contentRef in contentRefs)
        {
            string livePath = Path.Combine(_layout.ContentRoot(userId), contentRef);

            if (File.Exists(livePath))
                continue;

            await MoveIfPresentAsync(
                Path.Combine(_layout.ArchiveContentRoot(userId), contentRef),
                livePath,
                cancellationToken);
        }
    }

    /// <summary>Reads the archived streams a project owns.</summary>
    /// <remarks>The entity store lists live streams only, so the archived ones are read from the mirror directly.</remarks>
    /// <param name="userId">Id of the user the project belongs to.</param>
    /// <param name="projectId">Id of the project being restored.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The archived streams that name the project. Empty when none. Never null.</returns>
    private async Task<IReadOnlyList<EventStream>> ReadArchivedStreamsAsync(
        string userId,
        string projectId,
        CancellationToken cancellationToken)
    {
        string archivedEntitiesRoot = _layout.ArchiveEventStreamEntitiesRoot(userId);

        if (!Directory.Exists(archivedEntitiesRoot))
            return [];

        List<EventStream> streams = [];

        foreach (string filePath in Directory.EnumerateFiles(archivedEntitiesRoot, "*.json", SearchOption.TopDirectoryOnly))
        {
            string json = await File.ReadAllTextAsync(filePath, cancellationToken);
            EventStream? stream = JsonSerializer.Deserialize<EventStream>(json, SpondereJson.Options);

            if (stream is not null && stream.ProjectRef == projectId)
                streams.Add(stream);
        }

        return streams;
    }

    /// <summary>Moves the archived streams' entities and tapes back to their live paths.</summary>
    /// <remarks>
    /// Each stream's entity and tape come back together, and the entity is what the store lists once the project
    /// is restored. The server's cached tape store is not touched here: a restored stream is re-opened on its next
    /// append, which reads the tape from the live path.
    /// </remarks>
    /// <param name="userId">Id of the user the project belongs to.</param>
    /// <param name="streams">The streams being restored.</param>
    /// <param name="cancellationToken">Cancels the moves.</param>
    private async Task RestoreStreamsAsync(
        string userId,
        IReadOnlyList<EventStream> streams,
        CancellationToken cancellationToken)
    {
        foreach (EventStream stream in streams)
        {
            await MoveIfPresentAsync(
                Path.Combine(_layout.ArchiveEventStreamEntitiesRoot(userId), $"{stream.Id}.json"),
                Path.Combine(_layout.EventStreamEntitiesRoot(userId), $"{stream.Id}.json"),
                cancellationToken);

            await MoveIfPresentAsync(
                Path.Combine(_layout.ArchiveEventStreamTapesRoot(userId), $"{stream.Id}.jsonl"),
                Path.Combine(_layout.EventStreamTapesRoot(userId), $"{stream.Id}.jsonl"),
                cancellationToken);
        }
    }

    /// <summary>Moves a file when the source exists.</summary>
    /// <remarks>A missing source is not a failure: the archive is built by moves, so a repeat archive or a restore
    /// over a partially archived entity finds the file already gone.</remarks>
    /// <param name="sourcePath">Path of the file to move, when it exists.</param>
    /// <param name="destinationPath">Path the file takes.</param>
    /// <param name="cancellationToken">Cancels the move.</param>
    private static async Task MoveIfPresentAsync(
        string sourcePath,
        string destinationPath,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(sourcePath))
            return;

        await FileMover.MoveAsync(sourcePath, destinationPath, cancellationToken);
    }
}
