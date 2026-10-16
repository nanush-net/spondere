namespace Spondere.Client.Projections;

/// <summary>Describes which state slots a mutation touched.</summary>
/// <remarks>
/// The UI applies these hints incrementally rather than scanning every slot on each notification.
/// </remarks>
public sealed record ProjectionChange
{
    /// <summary>The value slots the mutation touched.</summary>
    public IReadOnlyList<string> ChangedValueSlots { get; }

    /// <summary>The collection slots the mutation touched.</summary>
    public IReadOnlyList<CollectionChange> ChangedCollectionSlots { get; }

    /// <summary>Whether the change describes a full rebuild rather than a targeted delta.</summary>
    /// <value>True for a rebuild. The UI ignores the slot lists, which are empty, and reads all state.</value>
    public bool IsFull { get; }

    /// <summary>Creates a state change.</summary>
    /// <param name="changedValueSlots">The value slots the mutation touched.</param>
    /// <param name="changedCollectionSlots">The collection slots the mutation touched.</param>
    /// <param name="isFull">Whether the change describes a full rebuild.</param>
    public ProjectionChange(
        IReadOnlyList<string> changedValueSlots,
        IReadOnlyList<CollectionChange> changedCollectionSlots,
        bool isFull = false)
    {
        ChangedValueSlots = changedValueSlots;
        ChangedCollectionSlots = changedCollectionSlots;
        IsFull = isFull;
    }

    /// <summary>A change describing a full rebuild.</summary>
    public static ProjectionChange Full { get; } = new([], [], isFull: true);

    /// <summary>What changed in one collection slot.</summary>
    public sealed record CollectionChange
    {
        /// <summary>The name of the collection slot.</summary>
        public string SlotName { get; }

        /// <summary>The items the mutation added.</summary>
        public IReadOnlyList<CollectionItem> AddedItems { get; }

        /// <summary>The items the mutation updated.</summary>
        public IReadOnlyList<CollectionItem> UpdatedItems { get; }

        /// <summary>Creates a collection change.</summary>
        /// <param name="slotName">Name of the collection slot.</param>
        /// <param name="addedItems">Items the mutation added.</param>
        /// <param name="updatedItems">Items the mutation updated.</param>
        public CollectionChange(
            string slotName,
            IReadOnlyList<CollectionItem> addedItems,
            IReadOnlyList<CollectionItem> updatedItems)
        {
            SlotName = slotName;
            AddedItems = addedItems;
            UpdatedItems = updatedItems;
        }
    }
}
