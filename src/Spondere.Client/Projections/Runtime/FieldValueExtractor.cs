using System.Text.Json;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Client.Projections;

/// <summary>Reads values out of event envelopes and content streams according to field mappings.</summary>
/// <remarks>Holds no state; the reducer and the stream binder call it.</remarks>
internal static class FieldValueExtractor
{
    /// <summary>Reads the value a field mapping names.</summary>
    /// <param name="mapping">The mapping to read.</param>
    /// <param name="eventStreamId">The event stream id, or null.</param>
    /// <param name="envelope">The event envelope, or null when the value comes from a stream.</param>
    /// <param name="streamNodeId">The stream's node id, or null when the value comes from an event.</param>
    /// <param name="streamRunId">The stream's run id, or null when the value comes from an event.</param>
    /// <param name="streamSeq">The sequence a live row is created at, or null when the value comes from an event.</param>
    /// <param name="streamLoopIteration">The loop iteration a live row belongs to, or null outside a loop or when the value comes from an event.</param>
    /// <returns>The value the mapping names, or null when the mapping is a literal or the field is absent.</returns>
    internal static object? ExtractValue(FieldMapping mapping, string? eventStreamId, EventEnvelope? envelope, string? streamNodeId, Guid? streamRunId, long? streamSeq, int? streamLoopIteration = null)
    {
        if (mapping.Source is null)
            return mapping.LiteralValue;

        return mapping.Source.Value switch
        {
            ValueSource.EventEnvelopeField => ExtractEnvelopeField(envelope, mapping.SourceFieldName),
            ValueSource.EventDataField => ExtractDataField(envelope, mapping.SourceFieldName),
            ValueSource.EventData => ExtractDataPayload(envelope),
            ValueSource.StreamField => ExtractStreamField(streamNodeId, streamRunId, streamSeq, mapping.SourceFieldName, streamLoopIteration),
            ValueSource.EventStreamId => eventStreamId,
            _ => null,
        };
    }

    /// <summary>Reports whether an event matches every filter condition.</summary>
    /// <param name="filters">The conditions to match.</param>
    /// <param name="envelope">The event to test.</param>
    /// <returns>True when every condition matches; false otherwise.</returns>
    internal static bool MatchesFilters(IReadOnlyList<FilterCondition> filters, EventEnvelope envelope)
    {
        foreach (FilterCondition filter in filters)
        {
            bool matches = filter.FilterType switch
            {
                FilterType.EventType => envelope.Type == filter.Value,
                FilterType.NodeType => envelope.NodeType == filter.Value,
                FilterType.RunId => envelope.RunId?.ToString() == filter.Value,
                FilterType.EventDataField => ExtractDataField(envelope, filter.EventDataFieldName)?.ToString() == filter.Value,
                FilterType.EventDataFieldContains => HasDataFieldValue(envelope, filter.EventDataFieldName, filter.Value),
                FilterType.EventDataFieldNotContains => !HasDataFieldValue(envelope, filter.EventDataFieldName, filter.Value),
                _ => false,
            };

            if (!matches)
                return false;
        }

        return true;
    }

    /// <summary>Reports whether an item matches every match condition.</summary>
    /// <param name="matchConditions">The conditions to match.</param>
    /// <param name="item">The item to test.</param>
    /// <param name="eventStreamId">The event stream id, or null.</param>
    /// <param name="envelope">The event envelope, or null when the values come from a stream.</param>
    /// <param name="streamNodeId">The stream's node id, or null when the values come from an event.</param>
    /// <param name="streamRunId">The stream's run id, or null when the values come from an event.</param>
    /// <param name="streamSeq">The sequence a live row is created at, or null when the values come from an event.</param>
    /// <param name="streamLoopIteration">The loop iteration a live row belongs to, or null when the values come from an event.</param>
    /// <returns>True when every condition matches; false otherwise.</returns>
    internal static bool MatchesItem(IReadOnlyList<FieldMapping> matchConditions, CollectionItem item, string? eventStreamId, EventEnvelope? envelope, string? streamNodeId, Guid? streamRunId, long? streamSeq, int? streamLoopIteration = null)
    {
        foreach (FieldMapping condition in matchConditions)
        {
            object? expected = ExtractValue(condition, eventStreamId, envelope, streamNodeId, streamRunId, streamSeq, streamLoopIteration);
            object? actual = item.GetField(condition.TargetItemFieldName);

            if (!ValuesEqual(expected, actual))
                return false;
        }

        return true;
    }

    /// <summary>Reads a field of the event envelope by name.</summary>
    /// <param name="envelope">The envelope to read, or null.</param>
    /// <param name="fieldName">The field's name.</param>
    /// <returns>The field's value as text, or null when the envelope or field is absent.</returns>
    private static object? ExtractEnvelopeField(EventEnvelope? envelope, string? fieldName)
    {
        if (envelope is null || fieldName is null)
            return null;

        return fieldName.ToLowerInvariant() switch
        {
            "type" => envelope.Type,
            "kind" => ClassifyEventKind(envelope),
            "schema_version" => envelope.SchemaVersion,
            "timestamp" => envelope.Timestamp,
            "run_id" => envelope.RunId?.ToString(),
            "parent_run_id" => envelope.ParentRunId?.ToString(),
            "node_id" => envelope.NodeId,
            "node_type" => envelope.NodeType,
            "loop_context" => ExtractLoopContext(envelope),
            "loop_iteration" => envelope?.LoopContext.GetLoopIteration()?.ToString(),
            "seq" => envelope.Seq?.ToString(),
            "content_infos" => ExtractContentInfos(envelope),
            _ => null,
        };
    }

    /// <summary>Reports whether a data field carries the given value.</summary>
    /// <remarks>An array field matches when an element equals the value. A string field matches on equality. A missing or null field never matches. The tags payload is an array of strings; the match is ordinal.</remarks>
    /// <param name="envelope">The envelope to inspect, or null.</param>
    /// <param name="fieldName">The data field name to look up.</param>
    /// <param name="value">The value the field must carry.</param>
    /// <returns>True when the field carries the value; false otherwise.</returns>
    private static bool HasDataFieldValue(EventEnvelope? envelope, string? fieldName, string? value)
    {
        if (envelope?.Data is not JsonElement jsonEl || value is null || fieldName is null)
            return false;

        if (jsonEl.ValueKind != JsonValueKind.Object)
            return false;

        if (!jsonEl.TryGetProperty(fieldName, out JsonElement prop))
            return false;

        return prop.ValueKind switch
        {
            JsonValueKind.Array => prop.EnumerateArray().Any(e => e.ValueKind == JsonValueKind.String && string.Equals(e.GetString(), value, StringComparison.Ordinal)),
            JsonValueKind.String => string.Equals(prop.GetString(), value, StringComparison.Ordinal),
            _ => false,
        };
    }

    /// <summary>Reads the event's whole data payload as raw JSON text.</summary>
    /// <remarks>
    /// The payload is handed on as text rather than as fields, so a projection can carry an event whose
    /// type it knows nothing about and a renderer can parse it once. Every emitter writes a flat bag of
    /// scalars today, but nothing here depends on that.
    /// </remarks>
    /// <param name="envelope">The envelope to read, or null.</param>
    /// <returns>The payload as JSON text, or null when the envelope carries no payload.</returns>
    private static string? ExtractDataPayload(EventEnvelope? envelope)
    {
        if (envelope?.Data is not JsonElement payload)
            return null;

        return payload.ValueKind == JsonValueKind.Null ? null : payload.GetRawText();
    }

    /// <summary>Reads the event's loop context as raw JSON text.</summary>
    /// <param name="envelope">The envelope to read, or null.</param>
    /// <returns>The loop context array as JSON text, or null when the event is outside a loop.</returns>
    private static string? ExtractLoopContext(EventEnvelope? envelope)
    {
        if (envelope?.LoopContext is not { Count: > 0 } loopContext)
            return null;

        return JsonSerializer.Serialize(loopContext, SpondereJson.Options);
    }

    /// <summary>Reads the event's content array as raw JSON text.</summary>
    /// <remarks>
    /// The array travels as one value because projection state carries primitives only, so each entry's reference
    /// and media metadata stay together.
    /// </remarks>
    /// <param name="envelope">The envelope to read, or null.</param>
    /// <returns>The content array as JSON text, or null when the event carries no content.</returns>
    private static string? ExtractContentInfos(EventEnvelope? envelope)
    {
        if (envelope?.ContentInfos is not { Count: > 0 } contentInfos)
            return null;

        return JsonSerializer.Serialize(contentInfos, SpondereJson.Options);
    }

    /// <summary>Classifies the event by who emits its type.</summary>
    /// <param name="envelope">The envelope to classify, or null.</param>
    /// <returns>"structural" when the engine emits the type, "semantic" otherwise, or null when the envelope is absent.</returns>
    private static string? ClassifyEventKind(EventEnvelope? envelope)
    {
        if (envelope is null)
            return null;

        return StructuralEventTypes.IsStructural(envelope.Type) ? "structural" : "semantic";
    }

    /// <summary>Reads a field of the event's data payload by name.</summary>
    /// <remarks>Event data arrives as JSON, because the envelope was deserialized from the server's response on both the rebuild and the live path.</remarks>
    /// <param name="envelope">The envelope to read, or null.</param>
    /// <param name="fieldName">The field's name.</param>
    /// <returns>The field's value as text, or null when the envelope, the payload, or the field is absent.</returns>
    private static object? ExtractDataField(EventEnvelope? envelope, string? fieldName)
    {
        if (envelope is null || envelope.Data is null || fieldName is null)
            return null;

        if (envelope.Data is JsonElement jsonEl)
        {
            if (jsonEl.ValueKind == JsonValueKind.Object && jsonEl.TryGetProperty(fieldName, out JsonElement propEl))
                return propEl.ValueKind == JsonValueKind.Null ? null : propEl.ToString();

            return null;
        }

        return null;
    }

    /// <summary>Reads a field of the live row a stream creates by name.</summary>
    /// <remarks>
    /// The node id and the run id come from the stream's identity. The sequence is the state's sequence at the
    /// moment the row is created, which is where the row belongs in the timeline: a live row has no event of its
    /// own, so its position is the newest event reduced when it appeared.
    /// </remarks>
    /// <param name="streamNodeId">The stream's node id, or null.</param>
    /// <param name="streamRunId">The stream's run id, or null.</param>
    /// <param name="streamSeq">The sequence the row is created at, or null.</param>
    /// <param name="streamLoopIteration">The loop iteration the row's node runs in, or null outside a loop.</param>
    /// <param name="fieldName">The field's name.</param>
    /// <returns>The field's value as text, or null when the field is absent.</returns>
    private static object? ExtractStreamField(string? streamNodeId, Guid? streamRunId, long? streamSeq, string? fieldName, int? streamLoopIteration = null)
    {
        if (fieldName is null)
            return null;

        return fieldName.ToLowerInvariant() switch
        {
            "node_id" => streamNodeId,
            "run_id" => streamRunId?.ToString(),
            "seq" => streamSeq?.ToString(),
            "loop_iteration" => streamLoopIteration?.ToString(),
            _ => null,
        };
    }

    /// <summary>Compares two values as text.</summary>
    /// <param name="expected">The expected value, or null.</param>
    /// <param name="actual">The actual value, or null.</param>
    /// <returns>True when both are null, or both are non-null and equal as text; false otherwise.</returns>
    private static bool ValuesEqual(object? expected, object? actual)
    {
        if (expected is null && actual is null)
            return true;

        if (expected is null || actual is null)
            return false;

        return string.Equals(expected.ToString(), actual.ToString(), StringComparison.Ordinal);
    }
}
