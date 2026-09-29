using Spondere.Core.Config;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

internal sealed class ArchetypeTypeInfo : EntityTypeInfo<Archetype>
{
    public override string GetId(Archetype entity) => entity.Id;

    public override bool MatchesFilter(Archetype entity, StoreFilter filter)
    {
        foreach (KeyValuePair<string, string> predicate in filter.Predicates)
        {
            if (predicate.Key == "validation_hash" && entity.ValidationHash != predicate.Value)
                return false;
        }

        return true;
    }
}