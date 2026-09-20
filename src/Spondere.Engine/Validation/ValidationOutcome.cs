using Spondere.Core.Graphs;

namespace Spondere.Engine.Validation;

internal sealed record ValidationOutcome
{
    public ValidatedGraph? Graph { get; }

    public ValidationReport? Report { get; }

    private ValidationOutcome(ValidatedGraph? graph, ValidationReport? report)
    {
        Graph = graph;
        Report = report;
    }

    public static ValidationOutcome Passed(ValidatedGraph graph) => new(graph, null);

    public static ValidationOutcome Failed(ValidationReport report) => new(null, report);
}