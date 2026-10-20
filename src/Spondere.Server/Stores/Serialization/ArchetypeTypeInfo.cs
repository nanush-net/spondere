using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>Supplies the archetype store's entity-specific logic.</summary>
/// <remarks>The store's id is the archetype's own id. The only filter predicate is the validation hash.</remarks>
internal sealed class ArchetypeTypeInfo : EntityTypeInfo<Archetype>
{
    /// <summary>Reads the archetype's id.</summary>
    /// <param name="entity">The archetype to read.</param>
    /// <returns>The archetype's id.</returns>
    public override string GetId(Archetype entity) => entity.Id;

    /// <summary>Reports whether an archetype matches a filter.</summary>
    /// <remarks>An unrecognized predicate matches everything.</remarks>
    /// <param name="entity">The archetype to test.</param>
    /// <param name="filter">The filter to match against.</param>
    /// <returns>True when the archetype matches every predicate; false otherwise.</returns>
    public override bool MatchesFilter(Archetype entity, EntityStoreFilter filter)
    {
        foreach (KeyValuePair<string, string> predicate in filter.Predicates)
        {
            if (predicate.Key == "validation_hash" && entity.ValidationHash != predicate.Value)
                return false;
        }

        return true;
    }
}
