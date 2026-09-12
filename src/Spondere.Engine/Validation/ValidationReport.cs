namespace Spondere.Engine.Validation;

internal sealed record ValidationIssue
{
    public string Check { get; }

    public string? Key { get; }

    public string Problem { get; }

    public string Resolution { get; }

    public ValidationIssue(string check, string? key, string problem, string resolution)
    {
        Check = check;
        Key = key;
        Problem = problem;
        Resolution = resolution;
    }
}

internal sealed record ValidationReport
{
    public IReadOnlyList<ValidationIssue> Issues { get; }

    public ValidationReport(IReadOnlyList<ValidationIssue> issues)
    {
        Issues = issues;
    }
}