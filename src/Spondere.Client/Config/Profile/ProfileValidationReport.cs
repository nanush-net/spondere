namespace Spondere.Client.Config;

/// <summary>Every issue config validation found for a graph.</summary>
/// <remarks>
/// Carries the structural issues validation found, or the pool issues resolution raised. Keyed by the node id
/// and input name joined by a dot, so the UI maps an issue to its form field.
/// </remarks>
public sealed record ProfileValidationReport
{
    /// <summary>The issues found.</summary>
    /// <value>Empty when validation passed. Never null.</value>
    public IReadOnlyList<ConfigIssue> Issues { get; }

    /// <summary>Whether any issue was found.</summary>
    public bool HasIssues => Issues.Count > 0;

    /// <summary>Creates a config validation report.</summary>
    /// <param name="issues">The issues found.</param>
    public ProfileValidationReport(IReadOnlyList<ConfigIssue> issues)
    {
        Issues = issues;
    }

    /// <summary>A report with no issue.</summary>
    public static ProfileValidationReport Empty { get; } = new([]);
}
