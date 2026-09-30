namespace Spondere.Client.Projections;

// Targeted change hints describing which state slots a mutation touched.
// The VM applies these incrementally instead of scanning every slot on each
// notification. Full is the sentinel for full rebuilds (activate, catch-up):
// the VM refreshes everything from state. (D-ES-017)
public sealed record ProjectionChange
{
    public IReadOnlyList<string> ChangedValueSlots { get; }

    public IReadOnlyList<CollectionChange> ChangedCollectionSlots { get; }

    // True when the change describes a full rebuild rather than a targeted
    // delta. The VM ignores the (empty) slot lists and re-reads all state.
    public bool IsFull { get; }

    public ProjectionChange(
        IReadOnlyList<string> changedValueSlots,
        IReadOnlyList<CollectionChange> changedCollectionSlots,
        bool isFull = false)
    {
        ChangedValueSlots = changedValueSlots;
        ChangedCollectionSlots = changedCollectionSlots;
        IsFull = isFull;
    }

    public static ProjectionChange Full { get; } = new([], [], isFull: true);

    public sealed record CollectionChange
    {
        public string SlotName { get; }

        public IReadOnlyList<CollectionItem> AddedItems { get; }

        public IReadOnlyList<CollectionItem> UpdatedItems { get; }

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
