using Spondere.Core.Config;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

internal sealed class PromotedTypeInfo : EntityTypeInfo<Promoted>
{
    public override string GetId(Promoted entity) => entity.Id;

    public override bool MatchesFilter(Promoted entity, StoreFilter filter)
    {
        foreach (KeyValuePair<string, string> predicate in filter.Predicates)
        {
            switch (predicate.Key)
            {
                case "user_id":
                    if (entity.UserId != predicate.Value)
                        return false;
                    break;
                case "instance_ref":
                    if (entity.InstanceRef != predicate.Value)
                        return false;
                    break;
            }
        }

        return true;
    }
}