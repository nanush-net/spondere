using System.Text.Json;
using System.Text.Json.Serialization;

namespace Spondere.Abstractions.Infrastructure;

/// <summary>The one JSON profile the whole system serializes with.</summary>
/// <remarks>
/// Snake-case property naming, matching the event schema field names and the wire format. Every writer uses
/// this profile: event lines, entity stores, projection state, and remote stores.
/// </remarks>
public static class SpondereJson
{
    /// <summary>The shared serializer options.</summary>
    /// <value>Snake-case property naming with string enum values. Never null.</value>
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter() },
    };
}
