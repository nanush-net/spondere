namespace Spondere.Client.Projections;

// One field mapping: how to populate a target field on a state item.
// If Source is null, the value is a literal (the LiteralValue field).
// If Source is specified, SourceFieldName says which field to extract.
//
// Examples:
//   { TargetItemFieldName: "status", LiteralValue: "Streaming" }                    // literal
//   { TargetItemFieldName: "node_id", Source: EventEnvelopeField, SourceFieldName: "node_id" }      // from envelope
//   { TargetItemFieldName: "content_ref", Source: EventDataField, SourceFieldName: "content_ref" }  // from data payload
//   { TargetItemFieldName: "node_id", Source: StreamField, SourceFieldName: "node_id" }             // from content stream
//   { TargetItemFieldName: "stream_id", Source: StreamId }                                         // from bus delivery
internal sealed record FieldMapping
{
    // The item field to set.
    public string TargetItemFieldName { get; }

    // Where the value comes from. Null = literal value.
    public ValueSource? Source { get; }

    // For EventEnvelopeField / EventDataField / StreamField: which field to extract.
    // Null for StreamId and literal values.
    public string? SourceFieldName { get; }

    // For literal values (Source is null): the literal value as a string.
    public string? LiteralValue { get; }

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