namespace Spondere.Config;

// Outcome of config resolution. Carries the resolved config and any
// issues that occurred during resolution (pool validation failures,
// missing pool context). Pool validation issues use ConfigIssue
// (D-CS-030 shape) because pool validation is part of config validation.
public sealed record ResolutionResult
{
    public ResolvedConfig Config { get; }

    public IReadOnlyList<ConfigIssue> Issues { get; }

    public bool HasIssues => Issues.Count > 0;

    public ResolutionResult(ResolvedConfig config, IReadOnlyList<ConfigIssue> issues)
    {
        Config = config;
        Issues = issues;
    }
}