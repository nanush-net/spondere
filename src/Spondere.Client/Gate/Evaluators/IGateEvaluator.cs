namespace Spondere.Client.Gate;

/// <summary>One resource type's policy decision point inside the gate.</summary>
/// <remarks>
/// Each evaluator runs its own four-stage pipeline - resolve, permit/deny, supervision, consume - implementing
/// the stages relevant to its resource type. Within one evaluator all stages run and the outcome is the strictest
/// of the stages. The gate groups each declared parameter by its resource type.
/// </remarks>
internal interface IGateEvaluator
{
    /// <summary>The resource type this evaluator owns.</summary>
    string ResourceType { get; }

    /// <summary>Runs the evaluator's pipeline for one submission.</summary>
    /// <param name="input">The request context and the declarations for this resource type.</param>
    /// <param name="cancellationToken">Cancels the evaluation.</param>
    /// <returns>The pipeline's outcome. Never null.</returns>
    Task<GateEvaluatorResult> EvaluateAsync(GateEvaluatorInput input, CancellationToken cancellationToken);

    /// <summary>Drops the per-run state this evaluator holds for a released run.</summary>
    /// <remarks>Called by the gate at run release, after the terminal event is durable. Evaluators without per-run state do nothing.</remarks>
    /// <param name="runId">Id of the released run, in the same form the request carries.</param>
    void CleanupRun(string runId);
}
