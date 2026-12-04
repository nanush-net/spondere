namespace Spondere.Client.Projections;

/// <summary>Scans projection state for the content references its state shape declares.</summary>
/// <remarks>The engine uses this to pin the references, so content the projection displays is not evicted while the projection is active.</remarks>
internal sealed class ContentRefScanner
{
    private readonly HashSet<string> _contentRefValueSlots = [];

    private readonly Dictionary<string, HashSet<string>> _contentRefCollectionFields = [];

    internal ContentRefScanner(StateShape shape)
    {
        foreach (ValueSlot slot in shape.ValueSlots)
        {
            if (slot.FieldType == FieldType.ContentRef)
                _contentRefValueSlots.Add(slot.Name);
        }

        foreach (CollectionSlot slot in shape.CollectionSlots)
        {
            HashSet<string> refFields = [];
            foreach (FieldDef field in slot.CollectionItemFields)
            {
                if (field.FieldType == FieldType.ContentRef)
                    refFields.Add(field.FieldName);
            }

            if (refFields.Count > 0)
                _contentRefCollectionFields[slot.Name] = refFields;
        }
    }

    /// <summary>Scans state for every non-null content reference.</summary>
    /// <param name="state">The state to scan.</param>
    /// <returns>The content references found. Empty when state holds none.</returns>
    internal IEnumerable<string> Scan(ProjectionState state)
    {
        foreach (string slotName in _contentRefValueSlots)
        {
            if (state.ValueSlots.TryGetValue(slotName, out object? value) && value is string s)
                yield return s;
        }

        foreach (KeyValuePair<string, HashSet<string>> entry in _contentRefCollectionFields)
        {
            if (!state.CollectionSlots.TryGetValue(entry.Key, out List<CollectionItem>? collection))
                continue;

            foreach (CollectionItem item in collection)
            {
                foreach (string fieldName in entry.Value)
                {
                    object? value = item.GetField(fieldName);
                    if (value is string s)
                        yield return s;
                }
            }
        }
    }

    /// <summary>Reads the content references held by the named value slot.</summary>
    /// <param name="state">The state to read.</param>
    /// <param name="slotName">The value slot to read.</param>
    /// <returns>The content references in the slot, or nothing when the slot is not a content-ref slot.</returns>
    internal IEnumerable<string> ScanValueSlot(ProjectionState state, string slotName)
    {
        if (!_contentRefValueSlots.Contains(slotName))
            yield break;

        if (state.ValueSlots.TryGetValue(slotName, out object? value) && value is string s)
            yield return s;
    }

    /// <summary>Reads the content references the given items carry.</summary>
    /// <remarks>
    /// Reads the items given, without looking them up in state. Removed items are no longer in state, so the
    /// identity match <see cref="ScanChangedItems"/> relies on cannot find them.
    /// </remarks>
    /// <param name="slotName">The collection slot the items belong to.</param>
    /// <param name="items">The items to read.</param>
    /// <returns>The content references the items carry. Empty when the slot declares no content-ref fields.</returns>
    internal IEnumerable<string> ScanItemsDirect(string slotName, IReadOnlyList<CollectionItem> items)
    {
        if (!_contentRefCollectionFields.TryGetValue(slotName, out HashSet<string>? refFields))
            yield break;

        foreach (CollectionItem item in items)
        {
            foreach (string fieldName in refFields)
            {
                object? value = item.GetField(fieldName);
                if (value is string s)
                    yield return s;
            }
        }
    }

    /// <summary>Reads the content references held by state items matching the given changed items.</summary>
    /// <remarks>Matches state items to the changed items by reference identity, so the refs come from state, never from the change's own references.</remarks>
    /// <param name="state">The state to read.</param>
    /// <param name="slotName">The collection slot to read.</param>
    /// <param name="changedItems">The items the change reports as added or updated; used only as identity markers.</param>
    /// <returns>The content references the matching state items carry. Empty when the slot declares no content-ref fields.</returns>
    internal IEnumerable<string> ScanChangedItems(ProjectionState state, string slotName, IReadOnlyList<CollectionItem> changedItems)
    {
        if (!_contentRefCollectionFields.TryGetValue(slotName, out HashSet<string>? refFields))
            yield break;

        if (!state.CollectionSlots.TryGetValue(slotName, out List<CollectionItem>? collection))
            yield break;

        foreach (CollectionItem item in collection)
        {
            bool changed = false;
            foreach (CollectionItem candidate in changedItems)
            {
                if (ReferenceEquals(item, candidate))
                {
                    changed = true;
                    break;
                }
            }

            if (!changed)
                continue;

            foreach (string fieldName in refFields)
            {
                object? value = item.GetField(fieldName);
                if (value is string s)
                    yield return s;
            }
        }
    }
}
