using System.Text.Json;

namespace Spondere.Core.Events;

// One shared set of stream-line serialization settings - every writer of stream
// lines (event store, console mirror) serializes with these, so the console
// preview and the persisted file are the same text.
public static class EventStreamJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };
}