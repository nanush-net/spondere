using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

internal sealed class EventStreamTypeInfo : EntityTypeInfo<EventStream>
{
    public override string GetId(EventStream entity) => entity.Id;

    public override bool MatchesFilter(EventStream entity, StoreFilter filter)
    {
        foreach (KeyValuePair<string, string> predicate in filter.Predicates)
        {
            if (predicate.Key == "instance_ref" && entity.InstanceRef != predicate.Value)
                return false;
        }

        return true;
    }
}