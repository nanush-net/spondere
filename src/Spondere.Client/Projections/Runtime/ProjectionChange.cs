namespace Spondere.Client.Projections;

/// <summary>Describes which state slots a mutation touched, and the values they hold after it.</summary>
/// <remarks>
/// The UI applies these hints incrementally rather than scanning every slot on each notification.
/// A delta change carries the new values itself, so the UI never needs the full state to apply it.
/// </remarks>
public sealed record ProjectionChange
{
    /// <summary>The value slots the mutation touched, each with its new value.</summary>
    public IReadOnlyList<ValueSlotChange> ChangedValueSlots { get; }

    /// <summary>The collection slots the mutation touched.</summary>
    public IReadOnlyList<CollectionChange> ChangedCollectionSlots { get; }

    /// <summary>The state's last sequence number when the change was captured.</summary>
    /// <value>The sequence number the state had been reduced through. Irrelevant when <see cref="IsFull"/> is true: the UI reads the sequence number from the state.</value>
    public long LastSeq { get; }

    /// <summary>Whether the change describes a full rebuild rather than a targeted delta.</summary>
    /// <value>True for a rebuild. The UI ignores the slot lists, which are empty, and reads all state.</value>
    public bool IsFull { get; }

    /// <summary>Creates a state change.</summary>
    /// <param name="changedValueSlots">The value slots the mutation touched, each with its new value.</param>
    /// <param name="changedCollectionSlots">The collection slots the mutation touched.</param>
    /// <param name="lastSeq">The state's last sequence number when the change was captured.</param>
    /// <param name="isFull">Whether the change describes a full rebuild.</param>
    public ProjectionChange(
        IReadOnlyList<ValueSlotChange> changedValueSlots,
        IReadOnlyList<CollectionChange> changedCollectionSlots,
        long lastSeq,
        bool isFull = false)
    {
        ChangedValueSlots = changedValueSlots;
        ChangedCollectionSlots = changedCollectionSlots;
        LastSeq = lastSeq;
        IsFull = isFull;
    }

    /// <summary>A change describing a full rebuild.</summary>
    public static ProjectionChange Full { get; } = new([], [], lastSeq: 0, isFull: true);

    /// <summary>What changed in one collection slot.</summary>
    public sealed record CollectionChange
    {
        /// <summary>The name of the collection slot.</summary>
        public string SlotName { get; }

        /// <summary>The items the mutation added.</summary>
        public IReadOnlyList<CollectionItem> AddedItems { get; }

        /// <summary>The items the mutation updated.</summary>
        public IReadOnlyList<CollectionItem> UpdatedItems { get; }

        /// <summary>The items the mutation removed from the slot.</summary>
        /// <value>The items dropped by a slot's item ceiling. Empty when the mutation removed nothing.</value>
        public IReadOnlyList<CollectionItem> RemovedItems { get; }

        /// <summary>Creates a collection change.</summary>
        /// <param name="slotName">Name of the collection slot.</param>
        /// <param name="addedItems">Items the mutation added.</param>
        /// <param name="updatedItems">Items the mutation updated.</param>
        /// <param name="removedItems">Items the mutation removed. Null means none.</param>
        public CollectionChange(
            string slotName,
            IReadOnlyList<CollectionItem> addedItems,
            IReadOnlyList<CollectionItem> updatedItems,
            IReadOnlyList<CollectionItem>? removedItems = null)
        {
            SlotName = slotName;
            AddedItems = addedItems;
            UpdatedItems = updatedItems;
            RemovedItems = removedItems ?? [];
        }
    }
}

/// <summary>One value slot a mutation touched, with the value the slot holds after the mutation.</summary>
public sealed record ValueSlotChange
{
    /// <summary>The name of the value slot.</summary>
    public string SlotName { get; }

    /// <summary>The value the slot holds after the mutation.</summary>
    /// <value>The new value. Null when the slot was set to null.</value>
    public object? Value { get; }

    /// <summary>Creates a value slot change.</summary>
    /// <param name="slotName">Name of the value slot.</param>
    /// <param name="value">The value the slot holds after the mutation. Null when the slot was set to null.</param>
    public ValueSlotChange(string slotName, object? value)
    {
        SlotName = slotName;
        Value = value;
    }
}
