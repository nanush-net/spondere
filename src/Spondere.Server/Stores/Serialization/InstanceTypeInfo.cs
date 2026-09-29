using Spondere.Core.Config;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

internal sealed class InstanceTypeInfo : EntityTypeInfo<Instance>
{
    public override string GetId(Instance entity) => entity.Id;

    public override bool MatchesFilter(Instance entity, StoreFilter filter)
    {
        foreach (KeyValuePair<string, string> predicate in filter.Predicates)
        {
            switch (predicate.Key)
            {
                case "archetype_ref":
                    if (entity.ArchetypeRef != predicate.Value)
                        return false;
                    break;
                case "is_public":
                    if (entity.IsPublic.ToString().ToLowerInvariant() != predicate.Value)
                        return false;
                    break;
                case "category":
                    if (entity.Category != predicate.Value)
                        return false;
                    break;
            }
        }

        return true;
    }
}