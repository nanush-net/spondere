using System.Text.Json;
using System.Text.Json.Serialization;

namespace Spondere.Core.Persistence;

// One shared JSON serialization profile for the whole system: snake_case
// property naming, matching the event-schema field names and the wire format.
// Every serializer uses this - event lines, entity stores, projection state,
// remote stores - one settings object, not one per writer.
public static class SpondereJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter() },
    };
}
