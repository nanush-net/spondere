using System.Text.Json;
using Spondere.Core;
using Spondere.Core.Persistence;

namespace Spondere.Client.Projections;

// Serializes and deserializes ProjectionState to/from JSON for cache storage.
// Pure functions - no state. Uses SpondereJson.Options for snake_case naming
// consistency with the event stream format. (D-ES-018)
internal static class StateSerializer
{
    // Serialize projection state to a JSON string for cache storage.
    internal static string Serialize(ProjectionState state)
    {
        Dictionary<string, object?> stateObj = new()
        {
            ["last_seq"] = state.LastSeq,
            ["value_slots"] = state.ValueSlots,
            ["collection_slots"] = state.CollectionSlots.ToDictionary(
                kvp => kvp.Key,
                kvp => (object)kvp.Value.Select(item => item.Fields).ToList()),
        };

        return JsonSerializer.Serialize(stateObj, SpondereJson.Options);
    }

    // Deserialize projection state from a JSON string (cache file) into an
    // existing ProjectionState. Clears and repopulates slots in place.
    internal static void Deserialize(ProjectionState state, string serializedState)
    {
        using JsonDocument doc = JsonDocument.Parse(serializedState);

        if (doc.RootElement.TryGetProperty("last_seq", out JsonElement lastSeqEl) && lastSeqEl.TryGetInt64(out long lastSeq))
            state.LastSeq = lastSeq;

        if (doc.RootElement.TryGetProperty("value_slots", out JsonElement valueSlotsEl))
        {
            foreach (JsonProperty prop in valueSlotsEl.EnumerateObject())
            {
                if (state.ValueSlots.ContainsKey(prop.Name))
                    state.ValueSlots[prop.Name] = prop.Value.ValueKind == JsonValueKind.Null ? null : prop.Value.ToString();
            }
        }

        if (doc.RootElement.TryGetProperty("collection_slots", out JsonElement collectionSlotsEl))
        {
            foreach (JsonProperty slotProp in collectionSlotsEl.EnumerateObject())
            {
                if (!state.CollectionSlots.TryGetValue(slotProp.Name, out List<CollectionItem>? collection))
                    continue;

                collection.Clear();
                foreach (JsonElement itemEl in slotProp.Value.EnumerateArray())
                {
                    CollectionItem item = new();
                    foreach (JsonProperty fieldProp in itemEl.EnumerateObject())
                    {
                        item.SetField(fieldProp.Name, fieldProp.Value.ValueKind == JsonValueKind.Null ? null : fieldProp.Value.ToString());
                    }

                    collection.Add(item);
                }
            }
        }
    }
}
