namespace Spondere.Client.Projections;

/// <summary>How to populate one target field on a state item.</summary>
/// <remarks>
/// A mapping that names no source takes the value from its literal. A mapping that names a source takes the
/// value from the field named on the mapping.
/// </remarks>
internal sealed record FieldMapping
{
    /// <summary>The item field to set.</summary>
    public string TargetItemFieldName { get; }

    /// <summary>Where the value comes from.</summary>
    /// <value>Null when the value is the mapping's literal.</value>
    public ValueSource? Source { get; }

    /// <summary>The field to read the value from.</summary>
    /// <value>Set for an envelope field, a data field, or a stream field; null for the stream id and for a literal.</value>
    public string? SourceFieldName { get; }

    /// <summary>The literal value to set.</summary>
    /// <value>Set when <see cref="Source"/> is null; null otherwise.</value>
    public string? LiteralValue { get; }

    /// <summary>Creates a field mapping.</summary>
    /// <param name="targetItemFieldName">The item field to set.</param>
    /// <param name="source">Where the value comes from, or null for the literal.</param>
    /// <param name="sourceFieldName">The field to read the value from, or null.</param>
    /// <param name="literalValue">The literal value to set, or null.</param>
    public FieldMapping(
        string targetItemFieldName,
        ValueSource? source = null,
        string? sourceFieldName = null,
        string? literalValue = null)
    {
        TargetItemFieldName = targetItemFieldName;
        Source = source;
        SourceFieldName = sourceFieldName;
        LiteralValue = literalValue;
    }
}
