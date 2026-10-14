using System.Text.Json;
using Spondere.Abstractions.Events;
using Spondere.Core.Events;

namespace Spondere.Client.Projections;

// Pure value extraction from event envelopes and content streams based on
// field mappings. No state - static functions used by the reducer and
// stream binder. (D-ES-017 layer 1)
internal static class FieldValueExtractor
{
    // Extract a value from an event envelope or content stream based on a field mapping.
    // Returns null for literal mappings (handled by caller).
    internal static object? ExtractValue(FieldMapping mapping, string? eventStreamId, EventEnvelope? envelope, string? streamNodeId, Guid? streamRunId)
    {
        if (mapping.Source is null)
            return mapping.LiteralValue;

        return mapping.Source.Value switch
        {
            ValueSource.EventEnvelopeField => ExtractEnvelopeField(envelope, mapping.SourceFieldName),
            ValueSource.EventDataField => ExtractDataField(envelope, mapping.SourceFieldName),
            ValueSource.StreamField => ExtractStreamField(streamNodeId, streamRunId, mapping.SourceFieldName),
            ValueSource.EventStreamId => eventStreamId,
            _ => null,
        };
    }

    // Check if an event matches all filter conditions on a rule.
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
                _ => false,
            };

            if (!matches)
                return false;
        }

        return true;
    }

    // Check if a collection item matches all match conditions.
    internal static bool MatchesItem(IReadOnlyList<FieldMapping> matchConditions, CollectionItem item, string? eventStreamId, EventEnvelope? envelope, string? streamNodeId, Guid? streamRunId)
    {
        foreach (FieldMapping condition in matchConditions)
        {
            object? expected = ExtractValue(condition, eventStreamId, envelope, streamNodeId, streamRunId);
            object? actual = item.GetField(condition.TargetItemFieldName);

            if (!ValuesEqual(expected, actual))
                return false;
        }

        return true;
    }

    private static object? ExtractEnvelopeField(EventEnvelope? envelope, string? fieldName)
    {
        if (envelope is null || fieldName is null)
            return null;

        return fieldName.ToLowerInvariant() switch
        {
            "type" => envelope.Type,
            "schema_version" => envelope.SchemaVersion,
            "timestamp" => envelope.Timestamp,
            "run_id" => envelope.RunId?.ToString(),
            "parent_run_id" => envelope.ParentRunId?.ToString(),
            "node_id" => envelope.NodeId,
            "node_type" => envelope.NodeType,
            "seq" => envelope.Seq?.ToString(),
            _ => null,
        };
    }

    // Event data arrives as JsonElement after server round-trip (RemoteEventStreamStore
    // deserializes the response). The live path through the bus also receives the
    // persisted envelope from the server, so Data is always JsonElement.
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

    private static object? ExtractStreamField(string? streamNodeId, Guid? streamRunId, string? fieldName)
    {
        if (fieldName is null)
            return null;

        return fieldName.ToLowerInvariant() switch
        {
            "node_id" => streamNodeId,
            "run_id" => streamRunId?.ToString(),
            _ => null,
        };
    }

    private static bool ValuesEqual(object? expected, object? actual)
    {
        if (expected is null && actual is null)
            return true;

        if (expected is null || actual is null)
            return false;

        return string.Equals(expected.ToString(), actual.ToString(), StringComparison.Ordinal);
    }
}