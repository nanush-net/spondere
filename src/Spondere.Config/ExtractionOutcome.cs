using Spondere.Core.Config;

namespace Spondere.Config;

// Outcome of walking a graph for its config surface. Mirrors ValidationOutcome:
// the surface for resolved inputs, issues for states the walk could not
// classify (missing type registrations). Issues are surfaced to the user as
// typed, keyed entries - never silently dropped (D-CS-030).
public sealed record ExtractionOutcome
{
    public ConfigSurface Surface { get; }

    public IReadOnlyList<ConfigIssue> Issues { get; }

    public bool HasIssues => Issues.Count > 0;

    public ExtractionOutcome(ConfigSurface surface, IReadOnlyList<ConfigIssue> issues)
    {
        Surface = surface;
        Issues = issues;
    }
}