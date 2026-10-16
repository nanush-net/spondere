namespace Spondere.Client.Projections;

/// <summary>The state a projection maintains.</summary>
/// <remarks>
/// The definition declares the state's value slots and collection slots. The engine creates empty state from this
/// shape, and the rules and stream bindings populate it.
/// </remarks>
internal sealed record StateShape
{
    /// <summary>The state's value slots.</summary>
    public IReadOnlyList<ValueSlot> ValueSlots { get; }

    /// <summary>The state's collection slots.</summary>
    public IReadOnlyList<CollectionSlot> CollectionSlots { get; }

    /// <summary>Creates a state shape.</summary>
    /// <param name="valueSlots">The state's value slots.</param>
    /// <param name="collectionSlots">The state's collection slots.</param>
    public StateShape(
        IReadOnlyList<ValueSlot> valueSlots,
        IReadOnlyList<CollectionSlot> collectionSlots)
    {
        ValueSlots = valueSlots;
        CollectionSlots = collectionSlots;
    }
}
