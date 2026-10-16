namespace Spondere.Client.Projections;

/// <summary>A single named value in projection state.</summary>
/// <remarks>A value slot holds no items and is never appended to; a Set action updates it.</remarks>
internal sealed record ValueSlot
{
    /// <summary>The slot's name.</summary>
    public string Name { get; }

    /// <summary>The value's type.</summary>
    public FieldType FieldType { get; }

    /// <summary>Creates a value slot.</summary>
    /// <param name="name">The slot's name.</param>
    /// <param name="fieldType">The value's type.</param>
    public ValueSlot(string name, FieldType fieldType)
    {
        Name = name;
        FieldType = fieldType;
    }
}
