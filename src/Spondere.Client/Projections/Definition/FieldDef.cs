namespace Spondere.Client.Projections;

/// <summary>One field of a collection slot's item shape.</summary>
internal sealed record FieldDef
{
    /// <summary>The field's name.</summary>
    public string FieldName { get; }

    /// <summary>The field's type.</summary>
    public FieldType FieldType { get; }

    /// <summary>Creates a field definition.</summary>
    /// <param name="fieldName">The field's name.</param>
    /// <param name="fieldType">The field's type.</param>
    public FieldDef(string fieldName, FieldType fieldType)
    {
        FieldName = fieldName;
        FieldType = fieldType;
    }
}
