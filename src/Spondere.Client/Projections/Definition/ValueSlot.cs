namespace Spondere.Client.Projections;

// A value slot: a single named value in projection state.
// Has a name and a field type. No items, no append. Updated by Set actions.
// Examples: run_status (string), token_count (long).
internal sealed record ValueSlot
{
    public string Name { get; }

    public FieldType FieldType { get; }

    public ValueSlot(string name, FieldType fieldType)
    {
        Name = name;
        FieldType = fieldType;
    }
}