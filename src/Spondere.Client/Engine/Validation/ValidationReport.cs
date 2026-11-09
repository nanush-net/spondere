namespace Spondere.Client.Engine.Validation;

/// <summary>One problem validation found in a graph, with what to do about it.</summary>
internal sealed record ValidationIssue
{
    /// <summary>The name of the check that found the problem.</summary>
    public string Check { get; }

    /// <summary>The graph element the problem is about.</summary>
    /// <value>The node id, or the edge key. Null when the problem is not tied to one element.</value>
    public string? Key { get; }

    /// <summary>What is wrong.</summary>
    public string Problem { get; }

    /// <summary>What the author can do about it.</summary>
    public string Resolution { get; }

    /// <summary>Creates a validation issue.</summary>
    /// <param name="check">Name of the check that found the problem.</param>
    /// <param name="key">Graph element the problem is about, or null.</param>
    /// <param name="problem">What is wrong.</param>
    /// <param name="resolution">What the author can do about it.</param>
    public ValidationIssue(string check, string? key, string problem, string resolution)
    {
        Check = check;
        Key = key;
        Problem = problem;
        Resolution = resolution;
    }
}

/// <summary>Every problem validation found in a graph.</summary>
internal sealed record ValidationReport
{
    /// <summary>The problems found.</summary>
    /// <value>Never empty; a report exists only when a check failed.</value>
    public IReadOnlyList<ValidationIssue> Issues { get; }

    /// <summary>Creates a validation report.</summary>
    /// <param name="issues">The problems found.</param>
    public ValidationReport(IReadOnlyList<ValidationIssue> issues)
    {
        Issues = issues;
    }
}
