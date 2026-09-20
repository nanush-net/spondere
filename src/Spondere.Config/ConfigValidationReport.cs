namespace Spondere.Config;

// Config validation report (D-CS-030). Structural validation issues
// from ConfigValidator, or pool validation issues from ConfigResolver.
// Keyed by <node-id>.<input-name> so the UI maps issues to form fields.
public sealed record ConfigValidationReport
{
    public IReadOnlyList<ConfigIssue> Issues { get; }

    public bool HasIssues => Issues.Count > 0;

    public ConfigValidationReport(IReadOnlyList<ConfigIssue> issues)
    {
        Issues = issues;
    }

    public static ConfigValidationReport Empty { get; } = new([]);
}