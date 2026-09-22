namespace Spondere.Client.Projections;

// A field definition: name + type. Part of a collection slot's item shape.
// Declares what fields exist on each item in the collection.
internal sealed record FieldDef
{
    public string FieldName { get; }

    public FieldType FieldType { get; }

    public FieldDef(string fieldName, FieldType fieldType)
    {
        FieldName = fieldName;
        FieldType = fieldType;
    }
}