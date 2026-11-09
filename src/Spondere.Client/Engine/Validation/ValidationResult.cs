namespace Spondere.Client.Engine.Validation;

/// <summary>The result of validating a graph: either the validated graph or the report of what failed.</summary>
/// <remarks>Exactly one of the two is set.</remarks>
internal sealed record ValidationResult
{
    /// <summary>The validated graph.</summary>
    /// <value>Set when validation passed; null when it failed.</value>
    public IValidatedGraph? Graph { get; }

    /// <summary>The report of what failed.</summary>
    /// <value>Set when validation failed; null when it passed.</value>
    public ValidationReport? Report { get; }

    private ValidationResult(IValidatedGraph? graph, ValidationReport? report)
    {
        Graph = graph;
        Report = report;
    }

    /// <summary>Creates a passing outcome.</summary>
    /// <param name="graph">The validated graph.</param>
    /// <returns>An outcome carrying the graph. Never null.</returns>
    public static ValidationResult Passed(IValidatedGraph graph) => new(graph, null);

    /// <summary>Creates a failing outcome.</summary>
    /// <param name="report">The report of what failed.</param>
    /// <returns>An outcome carrying the report. Never null.</returns>
    public static ValidationResult Failed(ValidationReport report) => new(null, report);
}
