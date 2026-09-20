using System.Text.Json;

namespace Spondere.Core.Graphs;

// Per-node graph-author choices for config surfacing (D-GE-011, L2).
// Lives on GraphNode. Null when the graph author made no config choices.
//
// Two fields, three cases:
// - Input in SurfacedInputs + key in Values = graph default for a surfaced input
// - Input not in SurfacedInputs + key in Values = fixed value (not configurable)
// - Input in SurfacedInputs + key not in Values = surfaced with no graph default
//
// Resource types are auto-surfaced (L3, D-GE-015) - not in SurfacedInputs.
public sealed record NodeConfig
{
    public IReadOnlyList<string> SurfacedInputs { get; }

    public IReadOnlyDictionary<string, JsonElement> Values { get; }

    public NodeConfig(
        IReadOnlyList<string> surfacedInputs,
        IReadOnlyDictionary<string, JsonElement> values)
    {
        SurfacedInputs = surfacedInputs;
        Values = values;
    }
}