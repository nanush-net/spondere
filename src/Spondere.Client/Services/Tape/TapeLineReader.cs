using System.Text.Json;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Infrastructure;

namespace Spondere.Client.Services.Tape;

/// <summary>Reads tape lines into events, tolerating a line that does not deserialize.</summary>
/// <remarks>
/// A tape line that fails to parse is logged and skipped, never thrown: one bad line must not take down the
/// caller. Callers that need strict parsing should deserialize directly.
/// </remarks>
internal static class TapeLineReader
{
    /// <summary>Deserializes one tape line.</summary>
    /// <param name="line">The serialized event line.</param>
    /// <param name="eventStreamId">Id of the stream the line came from. Used only for the skip warning.</param>
    /// <param name="logger">Receives the skip warning.</param>
    /// <returns>The event, or null when the line does not deserialize.</returns>
    internal static EventEnvelope? Read(string line, string eventStreamId, ILogger logger)
    {
        try
        {
            return JsonSerializer.Deserialize<EventEnvelope>(line, SpondereJson.Options);
        }
        catch (JsonException exception)
        {
            logger.LogWarning(exception, "Skipping an undeserializable line in stream {EventStreamId}.", eventStreamId);
            return null;
        }
    }
}
