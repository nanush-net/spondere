using System.Text.Json;
using Spondere.Core.Config;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

internal sealed class PromotedSerializer : StoreSerializer<Promoted>
{
    private static readonly JsonSerializerOptions s_options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    public override JsonSerializerOptions Options => s_options;

    public override Promoted AssignId(Promoted entity, string id) => new(
        id,
        entity.UserId,
        entity.InstanceRef,
        entity.Display);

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