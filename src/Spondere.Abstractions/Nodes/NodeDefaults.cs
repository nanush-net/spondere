using System.Text.Json;

namespace Spondere.Abstractions.Nodes;

// D-GE-058: node author's default values for free-form inputs.
// Visible data, not hidden in ExecuteAsync. Parallel to NodeDescriptor.
// Values are JsonElement (graphs are JSON data, D-GE-001) - serializable
// without constraining to primitive types. Not in graph hash (node data,
// not graph data).
public sealed record NodeDefaults
{
    public required IReadOnlyDictionary<string, JsonElement> Values { get; init; }
}