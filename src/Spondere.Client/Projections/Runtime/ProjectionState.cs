using System.Collections.Generic;

namespace Spondere.Client.Projections;

// The live state of a projection: named value slots + named collection slots.
// Produced by the engine from the definition's state shape + reducer rules +
// stream bindings. The UI reads this state and renders it. State change
// notifications fire when the engine mutates state. (D-ES-017 layer 1 output)
//
// Value slots hold single typed values.
// Collection slots hold ordered lists of CollectionItem.
internal sealed class ProjectionState
{
    public Dictionary<string, object?> ValueSlots { get; } = [];

    public Dictionary<string, List<CollectionItem>> CollectionSlots { get; } = [];

    public long LastSeq { get; set; }

    // Create an empty state from a state shape.
    internal static ProjectionState FromShape(StateShape shape)
    {
        ProjectionState state = new();
        foreach (ValueSlot valueSlot in shape.ValueSlots)
            state.ValueSlots[valueSlot.Name] = null;
        foreach (CollectionSlot collectionSlot in shape.CollectionSlots)
            state.CollectionSlots[collectionSlot.Name] = [];
        return state;
    }
}