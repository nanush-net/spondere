namespace Spondere.Client.Projections;

// A collection slot: a named collection of items, all of the same kind.
// The user names the collection (e.g., "assistant_messages",
// "thinking_traces") and declares the shape of each item via ItemShape.
// Items are bags of key-value pairs at runtime (CollectionItem). No key field
// on the slot - match conditions for updates are declared on rules and stream
// bindings, not on the slot.
//
// Updated by Append (add item) and Update (find matching items, set fields)
// actions.
internal sealed record CollectionSlot
{
    public string Name { get; }

    // Shape of each item in this collection: what fields each item has.
    public IReadOnlyList<FieldDef> CollectionItemFields { get; }

    public CollectionSlot(string name, IReadOnlyList<FieldDef> collectionItemFields)
    {
        Name = name;
        CollectionItemFields = collectionItemFields;
    }
}
