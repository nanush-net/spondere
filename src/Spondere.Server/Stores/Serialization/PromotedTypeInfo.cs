using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>Supplies the promotion store's entity-specific logic.</summary>
/// <remarks>The store's id is the promotion record's own id. The filter predicates are the user id and the instance reference.</remarks>
internal sealed class PromotedTypeInfo : EntityTypeInfo<Promoted>
{
    /// <summary>Reads the promotion record's id.</summary>
    /// <param name="entity">The record to read.</param>
    /// <returns>The record's id.</returns>
    public override string GetId(Promoted entity) => entity.Id;

    /// <summary>Reports whether a promotion record matches a filter.</summary>
    /// <remarks>An unrecognized predicate matches everything.</remarks>
    /// <param name="entity">The record to test.</param>
    /// <param name="filter">The filter to match against.</param>
    /// <returns>True when the record matches every predicate; false otherwise.</returns>
    public override bool MatchesFilter(Promoted entity, EntityStoreFilter filter)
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
