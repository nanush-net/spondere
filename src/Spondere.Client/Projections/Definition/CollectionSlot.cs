namespace Spondere.Client.Projections;

/// <summary>One named collection of items in projection state.</summary>
/// <remarks>
/// The definition names the collection and declares the shape of each item. Items are bags of key and value
/// pairs at runtime. The slot carries no key field: the conditions that match items for an update are declared
/// on rules and stream bindings, not on the slot.
/// An Append action adds an item; an Update action finds matching items and sets their fields.
/// A slot that declares an item ceiling drops its oldest items past the ceiling. The drop is reported as removed
/// items, so a reader removes them from its own copy too.
/// </remarks>
internal sealed record CollectionSlot
{
    /// <summary>The collection's name.</summary>
    public string Name { get; }

    /// <summary>The fields each item in the collection has.</summary>
    public IReadOnlyList<FieldDef> CollectionItemFields { get; }

    /// <summary>The most items the slot retains.</summary>
    /// <value>The item ceiling, or null when the slot keeps every item appended to it.</value>
    public int? MaxItems { get; }

    /// <summary>Creates a collection slot.</summary>
    /// <param name="name">The collection's name.</param>
    /// <param name="collectionItemFields">Fields each item in the collection has.</param>
    /// <param name="maxItems">Item ceiling for the slot, or null to keep every item.</param>
    public CollectionSlot(string name, IReadOnlyList<FieldDef> collectionItemFields, int? maxItems = null)
    {
        Name = name;
        CollectionItemFields = collectionItemFields;
        MaxItems = maxItems;
    }
}
