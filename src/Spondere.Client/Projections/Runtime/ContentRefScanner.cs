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
}
