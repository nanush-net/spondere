using System.Text.Json;
using Spondere.Core.Config;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

internal sealed class ArchetypeSerializer : StoreSerializer<Archetype>
{
    private static readonly JsonSerializerOptions s_options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    public override JsonSerializerOptions Options => s_options;

    public override Archetype AssignId(Archetype entity, string id) => new(
        id,
        entity.Graph,
        entity.Layout,
        entity.ValidationHash);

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