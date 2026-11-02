using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>Supplies the event stream store's entity-specific logic.</summary>
/// <remarks>The store's id is the stream's own id. The filter predicates are the instance reference and the project reference.</remarks>
internal sealed class EventStreamTypeInfo : EntityTypeInfo<EventStream>
{
    /// <summary>Reads the stream's id.</summary>
    /// <param name="entity">The stream to read.</param>
    /// <returns>The stream's id.</returns>
    public override string GetId(EventStream entity) => entity.Id;

    /// <summary>Reports whether a stream matches a filter.</summary>
    /// <remarks>An unrecognized predicate matches everything.</remarks>
    /// <param name="entity">The stream to test.</param>
    /// <param name="filter">The filter to match against.</param>
    /// <returns>True when the stream matches every predicate; false otherwise.</returns>
    public override bool MatchesFilter(EventStream entity, EntityStoreFilter filter)
    {
        foreach (KeyValuePair<string, string> predicate in filter.Predicates)
        {
            switch (predicate.Key)
            {
                case "instance_ref":
                    if (entity.InstanceRef != predicate.Value)
                        return false;
                    break;
                case "project_ref":
                    if (entity.ProjectRef != predicate.Value)
                        return false;
                    break;
            }
        }

        return true;
    }
}
