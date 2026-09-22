namespace Spondere.Client.Projections;

// Scans projection state for content_ref values based on the state shape's
// field type declarations. Used by the engine to pin content refs so they
// are not evicted while the projection is active. (D-ES-019)
internal sealed class ContentRefScanner
{
    // Value slot names that hold content refs.
    private readonly HashSet<string> _contentRefValueSlots = [];

    // Collection slot name -> field names that hold content refs.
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

    // Scan state for all non-null content_ref string values.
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