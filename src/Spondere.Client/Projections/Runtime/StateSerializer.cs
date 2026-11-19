using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core;
using Spondere.Core.Persistence;

namespace Spondere.Client.Projections;

/// <summary>Serializes projection state to JSON and back for cache storage.</summary>
/// <remarks>Holds no state. Uses the shared serialization options, so the cache format matches the event stream format.</remarks>
internal static class StateSerializer
{
    /// <summary>Serializes projection state.</summary>
    /// <param name="state">The state to serialize.</param>
    /// <returns>The serialized state. Never null.</returns>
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

    /// <summary>Deserializes projection state into an existing state.</summary>
    /// <remarks>Clears and repopulates the declared slots in place. A slot the state does not declare is skipped, and a missing section leaves the state unchanged.</remarks>
    /// <param name="state">The state to populate.</param>
    /// <param name="serializedState">The serialized state to read.</param>
    /// <exception cref="JsonException"><paramref name="serializedState"/> is not valid JSON.</exception>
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
