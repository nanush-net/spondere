using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services.Entities;

public sealed partial class EntityService // Project
{
    /// <summary>Lists every project.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The projects. Empty when none exist. Never null.</returns>
    public Task<IReadOnlyList<Project>> ListProjectsAsync(CancellationToken cancellationToken) =>
        _projects.ListAsync(null, cancellationToken).AsTask();

    /// <summary>Reads a project by id.</summary>
    /// <param name="id">The project's id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The project, or null when it does not exist, which is an expected outcome.</returns>
    public Task<Project?> GetProjectAsync(string id, CancellationToken cancellationToken) =>
        _projects.ReadAsync(id, cancellationToken).AsTask();

    /// <summary>Creates a project.</summary>
    /// <remarks>The client mints the id, and the creation raises the entity-created event so every browser can update.</remarks>
    /// <param name="name">The project's display name.</param>
    /// <param name="directives">Standing instructions, one named directive each.</param>
    /// <param name="blackboardPath">Path of the blackboard file, or an empty string when none is designated.</param>
    /// <param name="knowledgeBaseSlots">Knowledge base slots.</param>
    /// <param name="cancellationToken">Cancels the create.</param>
    /// <returns>The created project. Never null.</returns>
    public async Task<Project> CreateProjectAsync(
        string name,
        IReadOnlyList<Directive> directives,
        string blackboardPath,
        IReadOnlyList<KnowledgeBaseSlot> knowledgeBaseSlots,
        CancellationToken cancellationToken)
    {
        Project project = new(EntityIds.NewId(), name, directives, blackboardPath, knowledgeBaseSlots);

        project = await _projects.CreateAsync(project, cancellationToken).AsTask();
        OnEntityCreated?.Invoke(project);
        return project;
    }

    /// <summary>Updates a project in place.</summary>
    /// <remarks>The single project-mutation path, which directives, blackboard, and knowledge base edits route through.</remarks>
    /// <param name="project">The project to persist.</param>
    /// <param name="cancellationToken">Cancels the update.</param>
    /// <returns>The persisted project. Never null.</returns>
    public Task<Project> UpdateProjectAsync(Project project, CancellationToken cancellationToken) =>
        _projects.UpdateAsync(project, cancellationToken).AsTask();

    /// <summary>Archives a project and everything that depends on it.</summary>
    /// <remarks>
    /// Not the generic delete: a project's archive cascades on the server to its streams, their tapes, and the
    /// content only they reference. The server reports one outcome, so the streams the client knew about are
    /// reported here as archived, which is what drops them from the roster cache.
    /// </remarks>
    /// <param name="projectId">Id of the project to archive.</param>
    /// <param name="cancellationToken">Cancels the reads and the archive.</param>
    /// <returns>True when the project was archived; false when it did not exist.</returns>
    public async Task<bool> ArchiveProjectAsync(string projectId, CancellationToken cancellationToken)
    {
        IReadOnlyList<EventStream> streams = await _eventStreamService.ListAsync(
            null, projectId, cancellationToken);

        bool archived = await _eventStreamService.ArchiveProjectAsync(projectId, cancellationToken);

        if (!archived)
            return false;

        foreach (EventStream stream in streams)
            OnEventStreamDeleted?.Invoke(stream.Id);

        return true;
    }
}
