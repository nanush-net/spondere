using System.Text.Json;

namespace Spondere.Core.Graphs;

/// <summary>The graph author's config choices for one node.</summary>
/// <remarks>
/// The two fields combine into three cases. An input listed in <see cref="SurfacedInputs"/> with a key in
/// <see cref="Values"/> is a graph default for a surfaced input. An input absent from
/// <see cref="SurfacedInputs"/> with a key in <see cref="Values"/> is a fixed value, not configurable. An
/// input listed in <see cref="SurfacedInputs"/> with no key in <see cref="Values"/> is surfaced with no
/// graph default.
/// A resource type surfaces itself, so it never appears in <see cref="SurfacedInputs"/>.
/// The three cases cover a value field exactly as they cover an input port: an input is a port or a value field
/// indifferently, and the difference between them is the route the value takes to the node, not the choice the
/// author makes here.
/// </remarks>
public sealed record NodeConfig
{
    /// <summary>The input names the graph author chose to surface.</summary>
    public IReadOnlyList<string> SurfacedInputs { get; }

    /// <summary>The values the graph author set, keyed by input name.</summary>
    public IReadOnlyDictionary<string, JsonElement> Values { get; }

    /// <summary>Creates the graph author's config choices for a node.</summary>
    /// <param name="surfacedInputs">Input names the author chose to surface.</param>
    /// <param name="values">Values the author set, keyed by input name.</param>
    public NodeConfig(
        IReadOnlyList<string> surfacedInputs,
        IReadOnlyDictionary<string, JsonElement> values)
    {
        SurfacedInputs = surfacedInputs;
        Values = values;
    }
}
