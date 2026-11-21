using Spondere.Abstractions.Capabilities.ToolCalls;
using Spondere.Abstractions.Tools;
using Spondere.Client.Gate.Results;
using Spondere.Client.Policy;

namespace Spondere.Client.Gate;

/// <summary>The gate core: runs the evaluators a call's declarations name, aggregates the outcomes, and runs the hold mechanism.</summary>
/// <remarks>
/// Groups each declared parameter by its resource type: one evaluator per resource, the Tool evaluator always. Aggregation
/// is a cascade, most strict wins: deny, then hold, then permit. The gate resolves user identity, project, and policy
/// itself - it never receives them from the caller. Stateless across requests: the full request travels with a hold,
/// and the only cross-request state is the completion map that delivers resolutions back to parked evaluations.
/// </remarks>
internal sealed class GateCore : IGate
{
    private readonly IReadOnlyDictionary<string, IGateEvaluator> _evaluators;
    private readonly Func<string, IReadOnlyList<ToolParameterDeclaration>?> _declarationsLookup;
    private readonly IPolicyProvider _policyProvider;
    private readonly Func<Guid?> _userId;
    private readonly Func<string, Task<string?>> _projectId;
    private readonly Func<GateRequest, CancellationToken, Task> _startHoldProcedure;
    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, TaskCompletionSource<GateHoldResolution>> _completions = [];

    /// <summary>Creates the gate over its evaluators and resolver seams.</summary>
    /// <param name="evaluators">One evaluator per resource type. The composition fails without the Tool evaluator. A duplicate resource type fails the composition.</param>
    /// <param name="declarationsLookup">Resolves a tool name to its declared parameters, or null when the catalog does not know the tool.</param>
    /// <param name="policyProvider">Gathers the policy bundle the evaluators read.</param>
    /// <param name="userId">Resolved signed-in user's id, or null when no user is signed in.</param>
    /// <param name="projectId">Resolves a stream id to the project the stream acts within, or null when the stream has none.</param>
    /// <param name="startHoldProcedure">Starts the hold procedure with the full request attached.</param>
    internal GateCore(
        IEnumerable<IGateEvaluator> evaluators,
        Func<string, IReadOnlyList<ToolParameterDeclaration>?> declarationsLookup,
        IPolicyProvider policyProvider,
        Func<Guid?> userId,
        Func<string, Task<string?>> projectId,
        Func<GateRequest, CancellationToken, Task> startHoldProcedure)
    {
        IReadOnlyDictionary<string, IGateEvaluator> evaluatorByResource = BuildEvaluatorByResource(evaluators);
        _evaluators = evaluatorByResource;
        _declarationsLookup = declarationsLookup;
        _policyProvider = policyProvider;
        _userId = userId;
        _projectId = projectId;
        _startHoldProcedure = startHoldProcedure;
    }

    private static Dictionary<string, IGateEvaluator> BuildEvaluatorByResource(IEnumerable<IGateEvaluator> evaluators)
    {
        Dictionary<string, IGateEvaluator> evaluatorByResource = new(StringComparer.Ordinal);

        foreach (IGateEvaluator evaluator in evaluators)
        {
            if (!evaluatorByResource.TryAdd(evaluator.ResourceType, evaluator))
                throw new ArgumentException(
                    $"A gate evaluator for resource type '{evaluator.ResourceType}' is already registered.",
                    nameof(evaluators));
        }

        if (!evaluatorByResource.ContainsKey(GateResourceTypes.Tool))
            throw new InvalidOperationException(
                "The gate requires a Tool evaluator; the composition is incomplete.");
        return evaluatorByResource;
    }

    /// <inheritdoc/>
    public async Task<GateResult> EvaluateAsync(GateRequest request, CancellationToken cancellationToken)
    {
        IReadOnlyList<ToolParameterDeclaration>? declarations = _declarationsLookup(request.ToolName);
        if (declarations is null)
            return DenyUnknownTool(request);

        IReadOnlyDictionary<string, IReadOnlyList<ToolParameterDeclaration>> declarationsByResource =
            BuildDeclarationsByResource(declarations);

        foreach (string resource in declarationsByResource.Keys)
        {
            if (!_evaluators.ContainsKey(resource))
                return DenyUnregisteredResource(request, resource);
        }

        Guid? user = _userId();
        if (user is null)
            return DenyNoUser();

        string? project = await _projectId(request.StreamId);
        if (project is null)
            return DenyNoProject();

        PolicyBundle policy;
        try
        {
            policy = await _policyProvider.GetPolicyAsync(
                user.Value, project, request.StreamId, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A policy the gate cannot gather is a policy it cannot enforce, so the call denies rather than runs open.
            return DenyPolicyUnavailable(exception);
        }

        return await EvaluateWithHoldsAsync(request, declarationsByResource, user, project, policy, cancellationToken);
    }

    /// <summary>Groups a tool's declared parameters by resource type.</summary>
    /// <param name="declarations">The tool's per-parameter declarations.</param>
    /// <returns>Each resource type with its declared parameters. Never null.</returns>
    private static IReadOnlyDictionary<string, IReadOnlyList<ToolParameterDeclaration>> BuildDeclarationsByResource(
        IReadOnlyList<ToolParameterDeclaration> declarations)
    {
        Dictionary<string, List<ToolParameterDeclaration>> groups = new(StringComparer.Ordinal);

        foreach (ToolParameterDeclaration declared in declarations)
        {
            // The Tool evaluator runs unconditionally; a Tool declaration in a tool definition is a defect.
            if (declared.Resource is null or GateResourceTypes.Tool)
                continue;

            if (!groups.TryGetValue(declared.Resource, out List<ToolParameterDeclaration>? group))
            {
                group = [];
                groups[declared.Resource] = group;
            }

            group.Add(declared);
        }

        return groups.ToDictionary(
            group => group.Key,
            group => (IReadOnlyList<ToolParameterDeclaration>)group.Value,
            StringComparer.Ordinal);
    }

    /// <summary>Runs the evaluation cycle: pipeline, then hold-and-resolve while a hold re-emerges.</summary>
    /// <param name="request">The submitted tool call.</param>
    /// <param name="declarationsByResource">The tool's declared parameters, grouped by resource type.</param>
    /// <param name="user">Resolved signed-in user's id, or null when no user is signed in.</param>
    /// <param name="project">Resolved project the call acts within, or null when the stream has none.</param>
    /// <param name="policy">The policy bundle gathered for this evaluation.</param>
    /// <param name="cancellationToken">Cancels the evaluation.</param>
    /// <returns>The final result after the aggregate is no longer a hold. Never null.</returns>
    private async Task<GateResult> EvaluateWithHoldsAsync(
        GateRequest request,
        IReadOnlyDictionary<string, IReadOnlyList<ToolParameterDeclaration>> declarationsByResource,
        Guid? user,
        string? project,
        PolicyBundle policy,
        CancellationToken cancellationToken)
    {
        GateHoldResolution? resolution = null;

        IReadOnlyList<GateEvaluatorResult> results = await RunEvaluatorsAsync(
            request, declarationsByResource, user, project, policy, resolution: null, cancellationToken);

        results = ApplySupervision(results, request.ToolName, declarationsByResource, policy, resolution: null);

        (GateEvaluatorOutcome outcome, string reason) = PickStrictestOutcome(results);

        while (outcome == GateEvaluatorOutcome.Hold)
        {
            resolution = await HoldAsync(request, cancellationToken);

            if (resolution.Decision == GateHoldDecision.EndRun)
                return EndRunResult(results, resolution);

            results = await RunEvaluatorsAsync(
                request, declarationsByResource, user, project, policy, resolution, cancellationToken);
            results = ApplySupervision(results, request.ToolName, declarationsByResource, policy, resolution);
            (outcome, reason) = PickStrictestOutcome(results);
        }

        return new GateResult(
            outcome == GateEvaluatorOutcome.Deny ? GateOutcome.Deny : GateOutcome.Permit,
            reason,
            results,
            holdResolution: resolution,
            envelope: outcome == GateEvaluatorOutcome.Permit ? GetPathEnvelope(results) : null);
    }

    /// <summary>Applies the supervision stage to the call and files its result into the trail.</summary>
    /// <remarks>
    /// Supervision runs once for the whole call, after the evaluators have run and before the cascade reads the trail:
    /// a requirement is a property of the tool and its declarations, not of one resource type. A requirement the
    /// call's resolution does not satisfy files a Hold result for the Tool resource, and the cascade picks it up like
    /// any other hold. An approved call files nothing, so the call proceeds.
    /// </remarks>
    /// <param name="results">The trail of the evaluation that just ran.</param>
    /// <param name="toolName">Name of the tool called.</param>
    /// <param name="declarationsByResource">The tool's declared parameters, grouped by resource type.</param>
    /// <param name="policy">The policy bundle gathered for this evaluation.</param>
    /// <param name="resolution">The hold's resolution on re-evaluation, or null on arrival.</param>
    /// <returns>The trail with the supervision result filed, or the trail unchanged. Never null.</returns>
    private static IReadOnlyList<GateEvaluatorResult> ApplySupervision(
        IReadOnlyList<GateEvaluatorResult> results,
        string toolName,
        IReadOnlyDictionary<string, IReadOnlyList<ToolParameterDeclaration>> declarationsByResource,
        PolicyBundle policy,
        GateHoldResolution? resolution)
    {
        if (resolution?.Decision is GateHoldDecision.Approve or GateHoldDecision.ApproveStream)
            return results;

        if (!SupervisionRequired(toolName, declarationsByResource, policy))
            return results;

        List<GateEvaluatorResult> withSupervision = [.. results];

        withSupervision.Add(new GateEvaluatorResult(
            GateResourceTypes.Tool, GateEvaluatorOutcome.Hold, "The call requires approval."));

        return withSupervision;
    }

    /// <summary>Answers whether policy requires a human resolution for any declaration of the call.</summary>
    /// <param name="toolName">Name of the tool called.</param>
    /// <param name="declarationsByResource">The tool's declared parameters, grouped by resource type.</param>
    /// <param name="policy">The policy bundle the HITL and tool restriction sections are read from.</param>
    /// <returns>True when a requirement covers a declaration of the call.</returns>
    private static bool SupervisionRequired(
        string toolName,
        IReadOnlyDictionary<string, IReadOnlyList<ToolParameterDeclaration>> declarationsByResource,
        PolicyBundle policy)
    {
        foreach ((string resource, IReadOnlyList<ToolParameterDeclaration> declarations) in declarationsByResource)
        {
            foreach (ToolParameterDeclaration declaration in declarations)
            {
                if (declaration.Action != null && SupervisionStage(resource, declaration.Action, toolName, policy))
                    return true;
            }
        }

        return false;
    }

    /// <summary>Answers whether policy requires a human resolution before the call proceeds.</summary>
    /// <remarks>
    /// The one supervision check the gate core calls, parameterized by the resource, the action, and the tool name.
    /// An empty HITL section means no requirement. This method is a placeholder that answers no requirement; the
    /// shared supervision component replaces it.
    /// </remarks>
    /// <param name="resource">The resource type the check runs for.</param>
    /// <param name="action">The action the declaration names for the parameter.</param>
    /// <param name="toolName">Name of the tool called.</param>
    /// <param name="policy">The policy bundle the HITL and tool restriction sections are read from.</param>
    /// <returns>True when a requirement covers the call.</returns>
    private static bool SupervisionStage(
        string resource,
        string action,
        string toolName,
        PolicyBundle policy)
    {
        // placeholder: the shared supervision component answers here
        return false;
    }

    /// <summary>Gets the compiled path envelope produced by a Path Evaluator from the results.</summary>
    /// <remarks>Only the Path evaluator carries an envelope. The capability layer receives one object for the call.</remarks>
    /// <param name="results">One result per evaluator run.</param>
    /// <returns>The Path evaluator path envelope, or null when the call does not use a path</returns>
    private static GatePathEnvelope? GetPathEnvelope(IReadOnlyList<GateEvaluatorResult> results)
    {
        foreach (GateEvaluatorResult result in results)
        {
            if (result.PathEnvelope is not null)
                return result.PathEnvelope;
        }

        return null;
    }

    /// <inheritdoc/>
    public void CleanupRun(Guid runId)
    {
        // placeholder: per-run fan-out lands with the budget evaluator's per-run channels
    }

    /// <inheritdoc/>
    public Task<bool> ResolveHoldAsync(GateHoldResolution resolution, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        bool delivered;

        lock (_gate)
        {
            delivered = _completions.Remove(resolution.RequestId, out TaskCompletionSource<GateHoldResolution>? completion);

            if (delivered)
                completion!.TrySetResult(resolution);
        }

        return Task.FromResult(delivered);
    }

    /// <summary>Runs every evaluator once and returns their results.</summary>
    /// <remarks>The trail follows the grouping's enumeration order. The order carries no meaning: aggregation is order-independent, and every grouped evaluator runs.</remarks>
    /// <param name="request">The submitted tool call.</param>
    /// <param name="declarationsByResource">The tool's declared parameters, grouped by resource type.</param>
    /// <param name="user">Resolved signed-in user's id, or null when no user is signed in.</param>
    /// <param name="project">Resolved project the call acts within, or null when the stream has none.</param>
    /// <param name="policy">The policy bundle gathered for this evaluation.</param>
    /// <param name="resolution">The hold's resolution on re-evaluation, or null on arrival.</param>
    /// <param name="cancellationToken">Cancels the evaluation.</param>
    /// <returns>One result per evaluator run. Never null.</returns>
    private async Task<IReadOnlyList<GateEvaluatorResult>> RunEvaluatorsAsync(
        GateRequest request,
        IReadOnlyDictionary<string, IReadOnlyList<ToolParameterDeclaration>> declarationsByResource,
        Guid? user,
        string? project,
        PolicyBundle policy,
        GateHoldResolution? resolution,
        CancellationToken cancellationToken)
    {
        List<GateEvaluatorResult> results = [];

        // The Tool evaluator always runs, checking if the tool is allowed and registered.
        IGateEvaluator toolEvaluator = _evaluators[GateResourceTypes.Tool];
        var toolEvalInput = new GateEvaluatorInput(request, [], user, project, policy, resolution);
        results.Add(await toolEvaluator.EvaluateAsync(toolEvalInput, cancellationToken));

        foreach ((string resource, IReadOnlyList<ToolParameterDeclaration> declarations) in declarationsByResource)
        {
            IGateEvaluator evaluator = _evaluators[resource];
            var evalInput = new GateEvaluatorInput(request, declarations, user, project, policy, resolution);
            results.Add(await evaluator.EvaluateAsync(evalInput, cancellationToken));
        }

        return results;
    }

    /// <summary>Parks the evaluation until its hold resolves.</summary>
    /// <remarks>
    /// The hold procedure is started with the full request attached; the resolution arrives through
    /// <see cref="ResolveHoldAsync"/> and is delivered back by request id. Cancellation abandons the hold: a canceled
    /// evaluation is denied, never auto-approved.
    /// </remarks>
    /// <param name="request">The submitted tool call the hold carries.</param>
    /// <param name="cancellationToken">Cancels the parked evaluation.</param>
    /// <returns>The user's resolution. Never null.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled while parked.</exception>
    private async Task<GateHoldResolution> HoldAsync(GateRequest request, CancellationToken cancellationToken)
    {
        TaskCompletionSource<GateHoldResolution> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        lock (_gate)
            _completions[request.RequestId] = completion;

        try
        {
            await _startHoldProcedure(request, cancellationToken);
            return await completion.Task.WaitAsync(cancellationToken);
        }
        finally
        {
            // A hold that died without resolving is denied, never auto-approved; the gate forgets the parked request.
            lock (_gate)
            {
                if (_completions.TryGetValue(request.RequestId, out TaskCompletionSource<GateHoldResolution>? current)
                    && ReferenceEquals(current, completion))
                    _completions.Remove(request.RequestId);
            }
        }
    }

    /// <summary>Picks the strictest outcome and its reason: deny, then hold, then permit.</summary>
    /// <param name="results">One result per evaluator run.</param>
    /// <returns>The strictest outcome and the reason of the evaluator that produced it. Never null.</returns>
    private static (GateEvaluatorOutcome Outcome, string Reason) PickStrictestOutcome(IReadOnlyList<GateEvaluatorResult> results)
    {
        foreach (GateEvaluatorResult result in results)
        {
            if (result.Outcome == GateEvaluatorOutcome.Deny)
                return (GateEvaluatorOutcome.Deny, result.Reason);
        }

        foreach (GateEvaluatorResult result in results)
        {
            if (result.Outcome == GateEvaluatorOutcome.Hold)
                return (GateEvaluatorOutcome.Hold, result.Reason);
        }

        return (GateEvaluatorOutcome.Permit, "All evaluators permitted the call.");
    }

    /// <summary>Builds the result for a call submitted with no user signed in.</summary>
    /// <returns>The deny result. Never null.</returns>
    private static GateResult DenyNoUser() =>
        new(GateOutcome.Deny, "No user is signed in.", []);

    /// <summary>Builds the result for a call whose stream resolves to no project.</summary>
    /// <returns>The deny result. Never null.</returns>
    private static GateResult DenyNoProject() =>
        new(GateOutcome.Deny, "The stream does not resolve to a project.", []);

    /// <summary>Builds the result for a call whose policy could not be gathered.</summary>
    /// <param name="exception">The failure that ended the gather.</param>
    /// <returns>The deny result. Never null.</returns>
    private static GateResult DenyPolicyUnavailable(Exception exception) =>
        new(GateOutcome.Deny, $"The policy could not be gathered: {exception.Message}", []);

    /// <summary>Builds the result for a call naming a tool the catalog does not know.</summary>
    /// <param name="request">The submitted tool call.</param>
    /// <returns>The deny result. Never null.</returns>
    private static GateResult DenyUnknownTool(GateRequest request) =>
        new(GateOutcome.Deny, $"Unknown tool '{request.ToolName}'.", []);

    /// <summary>Builds the result for a declaration naming a resource type no evaluator covers.</summary>
    /// <remarks>A missing evaluator is a defect in the system, not permission; the call denies and names the resource type.</remarks>
    /// <param name="request">The submitted tool call.</param>
    /// <param name="resource">Resource type no evaluator covers.</param>
    /// <returns>The deny result. Never null.</returns>
    private static GateResult DenyUnregisteredResource(GateRequest request, string resource) =>
        new(GateOutcome.Deny, $"No evaluator is registered for resource type '{resource}', declared by tool '{request.ToolName}'.", []);

    /// <summary>Builds the terminal result for an end-run resolution.</summary>
    /// <remarks>The end-run decision is terminal and never reaches a pipeline stage; re-evaluation short-circuits here.</remarks>
    /// <param name="results">The trail of the evaluation that held.</param>
    /// <param name="resolution">The end-run resolution.</param>
    /// <returns>The deny result carrying the end-run signal. Never null.</returns>
    private static GateResult EndRunResult(IReadOnlyList<GateEvaluatorResult> results, GateHoldResolution resolution) =>
        new(
            GateOutcome.EndRun,
            resolution.Message ?? "The user ended the run at the gate supervision request.",
            results,
            holdResolution: resolution);
}
