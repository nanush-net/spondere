namespace Spondere.Client.Projections;

// The state shape of a projection: named value slots + named collection slots.
// Declared by the projection definition. The engine creates empty state from
// this shape; rules and stream bindings populate it.
internal sealed record StateShape
{
    public IReadOnlyList<ValueSlot> ValueSlots { get; }

    public IReadOnlyList<CollectionSlot> CollectionSlots { get; }

    public StateShape(
        IReadOnlyList<ValueSlot> valueSlots,
        IReadOnlyList<CollectionSlot> collectionSlots)
    {
        ValueSlots = valueSlots;
        CollectionSlots = collectionSlots;
    }
}