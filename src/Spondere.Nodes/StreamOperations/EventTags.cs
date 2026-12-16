using Spondere.Abstractions.Events;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Parses and stamps the tags an emitting node puts on its events.</summary>
/// <remarks>
/// The wire shape is a comma-separated string on the emitting node's input port and an array of strings on
/// the event's data payload. Both directions of that split live here so every emitter applies the same rules:
/// split on commas, trim each value, drop the empties. An empty result means the event ships with no tags
/// field at all.
/// </remarks>
internal static class EventTags
{
    /// <summary>Parses a comma-separated tags string into its tags.</summary>
    /// <param name="raw">The raw port value. Null or whitespace parses to the empty list.</param>
    /// <returns>The tags in wire order, each trimmed, empties dropped. Empty when none remain.</returns>
    public static IReadOnlyList<string> Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return [];

        List<string> tags = [];
        foreach (string piece in raw.Split(','))
        {
            string trimmed = piece.Trim();
            if (trimmed.Length > 0)
                tags.Add(trimmed);
        }

        return tags;
    }

    /// <summary>Adds the tags array to an event's data payload.</summary>
    /// <remarks>An empty <paramref name="tags"/> leaves the payload untouched.</remarks>
    /// <param name="data">The payload dictionary being built for the event.</param>
    /// <param name="tags">The tags to stamp. The array is written as-is, so the payload carries them in port order.</param>
    public static void Apply(IDictionary<string, object?> data, IReadOnlyList<string> tags)
    {
        if (tags.Count > 0)
            data[EventDataFields.Tags] = tags.ToArray();
    }
}
