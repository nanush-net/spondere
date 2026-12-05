using Spondere.Abstractions.Events;

namespace Spondere.Client.Projections;

/// <summary>The fields one tape event's row carries.</summary>
/// <remarks>The events projection and a tape query both build rows from <see cref="Mappings"/>, so a row has one shape.</remarks>
internal static class EventRowFields
{
    /// <summary>The field mappings a tape event row is built from.</summary>
    /// <value>One mapping per row field, in the order the fields are set. Never null.</value>
    internal static IReadOnlyList<FieldMapping> Mappings { get; } =
    [
        new FieldMapping("type", ValueSource.EventEnvelopeField, sourceFieldName: "type"),
        new FieldMapping("kind", ValueSource.EventEnvelopeField, sourceFieldName: "kind"),
        new FieldMapping("timestamp", ValueSource.EventEnvelopeField, sourceFieldName: "timestamp"),
        new FieldMapping("seq", ValueSource.EventEnvelopeField, sourceFieldName: "seq"),
        new FieldMapping("node_id", ValueSource.EventEnvelopeField, sourceFieldName: "node_id"),
        new FieldMapping("node_type", ValueSource.EventEnvelopeField, sourceFieldName: "node_type"),
        new FieldMapping("run_id", ValueSource.EventEnvelopeField, sourceFieldName: "run_id"),
        new FieldMapping("loop_context", ValueSource.EventEnvelopeField, sourceFieldName: "loop_context"),
        new FieldMapping("content_infos", ValueSource.EventEnvelopeField, sourceFieldName: "content_infos"),
        new FieldMapping("data", ValueSource.EventData),
    ];

    /// <summary>Builds the row one event carries.</summary>
    /// <param name="eventStreamId">Id of the stream the event belongs to.</param>
    /// <param name="envelope">The event to build a row from.</param>
    /// <returns>The row, carrying the fields the events projection would have appended. Never null.</returns>
    internal static CollectionItem FromEnvelope(string eventStreamId, EventEnvelope envelope)
    {
        CollectionItem item = new();

        foreach (FieldMapping mapping in Mappings)
        {
            object? value = FieldValueExtractor.ExtractValue(
                mapping,
                eventStreamId,
                envelope,
                streamNodeId: null,
                streamRunId: null,
                streamSeq: null);

            item.SetField(mapping.TargetItemFieldName, value);
        }

        return item;
    }
}
