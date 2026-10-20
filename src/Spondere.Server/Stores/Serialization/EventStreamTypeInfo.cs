using Spondere.Core.Entities;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>Supplies the event stream store's entity-specific logic.</summary>
/// <remarks>The store's id is the stream's own id. The only filter predicate is the instance reference.</remarks>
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
            if (predicate.Key == "instance_ref" && entity.InstanceRef != predicate.Value)
                return false;
        }

        return true;
    }
}
