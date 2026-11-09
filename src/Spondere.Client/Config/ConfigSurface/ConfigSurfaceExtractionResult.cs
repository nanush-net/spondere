using Spondere.Core.Config;

namespace Spondere.Client.Config;

/// <summary>The result of walking a graph for its config surface.</summary>
/// <remarks>
/// Carries the surface for the inputs the walk resolved, and an issue for each state it could not classify,
/// such as a type that is not registered. Issues reach the user as typed, keyed entries and are never
/// dropped silently.
/// </remarks>
public sealed record ConfigSurfaceExtractionResult
{
    /// <summary>The config surface the walk extracted.</summary>
    public ConfigSurface Surface { get; }

    /// <summary>The issues the walk raised.</summary>
    /// <value>Empty when the walk classified every input. Never null.</value>
    public IReadOnlyList<ConfigIssue> Issues { get; }

    /// <summary>Whether the walk raised any issue.</summary>
    public bool HasIssues => Issues.Count > 0;

    /// <summary>Creates an extraction outcome.</summary>
    /// <param name="surface">The extracted config surface.</param>
    /// <param name="issues">The issues the walk raised.</param>
    public ConfigSurfaceExtractionResult(ConfigSurface surface, IReadOnlyList<ConfigIssue> issues)
    {
        Surface = surface;
        Issues = issues;
    }
}
