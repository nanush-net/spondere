using System.Collections.Generic;

namespace Spondere.Client.Projections;

/// <summary>The live state of a projection.</summary>
/// <remarks>
/// The engine builds the state from the definition's state shape and populates it through the reducer rules and
/// the stream bindings. The UI reads the state and renders it, and a state change notification fires whenever
/// the engine mutates it.
/// A value slot holds one typed value. A collection slot holds an ordered list of items.
/// </remarks>
public sealed class ProjectionState
{
    /// <summary>The value slots, keyed by slot name.</summary>
    public Dictionary<string, object?> ValueSlots { get; } = [];

    /// <summary>The collection slots, keyed by slot name.</summary>
    public Dictionary<string, List<CollectionItem>> CollectionSlots { get; } = [];

    /// <summary>The sequence number the state has been reduced through.</summary>
    public long LastSeq { get; set; }

    /// <summary>Creates an empty state from a state shape.</summary>
    /// <param name="shape">The shape to build state from.</param>
    /// <returns>An empty state holding every declared slot. Never null.</returns>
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
