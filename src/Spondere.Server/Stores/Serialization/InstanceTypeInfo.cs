using Spondere.Core.Config;
using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>Supplies the instance store's entity-specific logic.</summary>
/// <remarks>The store's id is the instance's own id. The filter predicates are the archetype reference, the public flag, and the category.</remarks>
internal sealed class InstanceTypeInfo : EntityTypeInfo<Instance>
{
    /// <summary>Reads the instance's id.</summary>
    /// <param name="entity">The instance to read.</param>
    /// <returns>The instance's id.</returns>
    public override string GetId(Instance entity) => entity.Id;

    /// <summary>Reports whether an instance matches a filter.</summary>
    /// <remarks>The public flag predicate is matched against its lower-case text form. An unrecognized predicate matches everything.</remarks>
    /// <param name="entity">The instance to test.</param>
    /// <param name="filter">The filter to match against.</param>
    /// <returns>True when the instance matches every predicate; false otherwise.</returns>
    public override bool MatchesFilter(Instance entity, EntityStoreFilter filter)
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
