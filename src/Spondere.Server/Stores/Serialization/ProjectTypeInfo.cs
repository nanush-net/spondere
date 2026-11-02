using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>Supplies the project store's entity-specific logic.</summary>
/// <remarks>
/// The store's id is the project's own id. No filter predicate is recognized, so every filter matches every
/// project - the alpha surfaces list the whole set.
/// </remarks>
internal sealed class ProjectTypeInfo : EntityTypeInfo<Project>
{
    /// <summary>Reads the project's id.</summary>
    /// <param name="entity">The project to read.</param>
    /// <returns>The project's id.</returns>
    public override string GetId(Project entity) => entity.Id;

    /// <summary>Reports whether a project matches a filter.</summary>
    /// <param name="entity">The project to test.</param>
    /// <param name="filter">The filter to match against.</param>
    /// <returns>True when the project matches every predicate; false otherwise.</returns>
    public override bool MatchesFilter(Project entity, EntityStoreFilter filter) => true;
}
