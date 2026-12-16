using System.Text.Json;
using Spondere.Abstractions.Events;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Reads typed values from an event's data payload.</summary>
internal static class EventDataReader
{
    /// <summary>Reads the <c>input_tokens</c> field off an InferenceCompleted payload.</summary>
    /// <param name="envelope">The event to read.</param>
    /// <returns>The input_tokens value, or null when it is absent, not a number, or negative.</returns>
    public static long? ReadInputTokens(EventEnvelope envelope)
    {
        if (envelope.Data is not JsonElement { ValueKind: JsonValueKind.Object } data)
            return null;
        if (!data.TryGetProperty(EventDataFields.InputTokens, out JsonElement tokens))
            return null;
        return tokens.ValueKind == JsonValueKind.Number && tokens.TryGetInt64(out long value) && value >= 0
            ? value
            : null;
    }

    /// <summary>Reads the tags array off any event's payload.</summary>
    /// <param name="envelope">The event to read.</param>
    /// <returns>The tag strings; empty when the field is absent, empty, or not an array of strings.</returns>
    public static IReadOnlyList<string> ReadTags(EventEnvelope envelope)
    {
        if (envelope.Data is not JsonElement { ValueKind: JsonValueKind.Object } data)
            return [];
        if (!data.TryGetProperty(EventDataFields.Tags, out JsonElement tags) || tags.ValueKind != JsonValueKind.Array)
            return [];

        List<string> result = [];
        foreach (JsonElement element in tags.EnumerateArray())
        {
            if (element.ValueKind == JsonValueKind.String && element.GetString() is { Length: > 0 } tag)
                result.Add(tag);
        }

        return result;
    }
}
