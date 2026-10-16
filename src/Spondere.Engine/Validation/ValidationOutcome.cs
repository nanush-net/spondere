using Spondere.Core.Graphs;

namespace Spondere.Engine.Validation;

/// <summary>The result of validating a graph: either the validated graph or the report of what failed.</summary>
/// <remarks>Exactly one of the two is set.</remarks>
internal sealed record ValidationOutcome
{
    /// <summary>The validated graph.</summary>
    /// <value>Set when validation passed; null when it failed.</value>
    public ValidatedGraph? Graph { get; }

    /// <summary>The report of what failed.</summary>
    /// <value>Set when validation failed; null when it passed.</value>
    public ValidationReport? Report { get; }

    private ValidationOutcome(ValidatedGraph? graph, ValidationReport? report)
    {
        Graph = graph;
        Report = report;
    }

    /// <summary>Creates a passing outcome.</summary>
    /// <param name="graph">The validated graph.</param>
    /// <returns>An outcome carrying the graph. Never null.</returns>
    public static ValidationOutcome Passed(ValidatedGraph graph) => new(graph, null);

    /// <summary>Creates a failing outcome.</summary>
    /// <param name="report">The report of what failed.</param>
    /// <returns>An outcome carrying the report. Never null.</returns>
    public static ValidationOutcome Failed(ValidationReport report) => new(null, report);
}
