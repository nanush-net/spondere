namespace Spondere.Client.Gate;

/// <summary>The gate core: routes a submitted call to its evaluators, aggregates their outcomes, and runs the hold mechanism.</summary>
/// <remarks>
/// Routes by the tool definition's mapping: one evaluator per mapped resource, the Tool evaluator always. Aggregation
/// is a cascade, most strict wins: deny, then hold, then permit. The gate resolves user identity, project, and policy
/// itself - it never receives them from the caller. Stateless across requests: the full request travels with a hold,
/// and the only cross-request state is the completion map routing resolutions back to parked evaluations.
/// </remarks>
internal sealed class GateCore : IGate
{
    private readonly IReadOnlyDictionary<string, IGateEvaluator> _evaluators;
    private readonly Func<string, IReadOnlyList<GateMapping>?> _mappingLookup;
    private readonly Func<Guid?> _userId;
    private readonly Func<Guid, Task<Guid?>> _projectId;
    private readonly Func<GateRequest, CancellationToken, Task> _startHoldProcedure;
    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, TaskCompletionSource<GateHoldResolution>> _completions = [];

    /// <summary>Creates the gate over its evaluators and resolver seams.</summary>
    /// <param name="evaluators">One evaluator per resource type. The composition fails without the Tool evaluator. A duplicate resource type fails the composition.</param>
    /// <param name="mappingLookup">Resolves a tool name to its gate mapping, or null when the catalog does not know the tool.</param>
    /// <param name="userId">Resolved signed-in user's id, or null when no user is signed in.</param>
    /// <param name="projectId">Resolved project a stream acts within, or null when the stream has none.</param>
    /// <param name="startHoldProcedure">Starts the hold procedure with the full request attached.</param>
    internal GateCore(
        IEnumerable<IGateEvaluator> evaluators,
        Func<string, IReadOnlyList<GateMapping>?> mappingLookup,
        Func<Guid?> userId,
        Func<Guid, Task<Guid?>> projectId,
        Func<GateRequest, CancellationToken, Task> startHoldProcedure)
    {
        Dictionary<string, IGateEvaluator> byResource = new(StringComparer.Ordinal);

        foreach (IGateEvaluator evaluator in evaluators)
        {
            if (!byResource.TryAdd(evaluator.ResourceType, evaluator))
                throw new ArgumentException(
                    $"A gate evaluator for resource type '{evaluator.ResourceType}' is already registered.",
                    nameof(evaluators));
        }

        if (!byResource.ContainsKey(GateResourceTypes.Tool))
            throw new InvalidOperationException(
                "The gate requires a Tool evaluator; the composition is incomplete.");

        _evaluators = byResource;
        _mappingLookup = mappingLookup;
        _userId = userId;
        _projectId = projectId;
        _startHoldProcedure = startHoldProcedure;
    }

    /// <inheritdoc/>
    public async Task<GateResult> EvaluateAsync(GateRequest request, CancellationToken cancellationToken)
    {
        IReadOnlyList<GateMapping>? mapping = _mappingLookup(request.ToolName);
        if (mapping is null)
            return DenyUnknownTool(request);

        GateRoutes routes = BuildRoutes(mapping);

        foreach (string resource in routes.ResourceTypes)
        {
            if (!_evaluators.ContainsKey(resource))
                return DenyUnregisteredResource(request, resource);
        }

        Guid? user = _userId();
        Guid? project = await _projectId(request.Context.StreamId);

        return await EvaluateWithHoldsAsync(request, routes, user, project, cancellationToken);
    }

    /// <summary>Pairs the mapping's resource types with their declared parameters.</summary>
    /// <remarks>which evaluators does this tool call go to, in what order, and which parameters does each one look at?</remarks>
    private readonly struct GateRoutes
    {
        /// <summary>The mapping's resource types.</summary>
        /// <remarks>The resource types are enumerated in first-appearance order. The order has no enforcement meaning - aggregation is order-independent, and every mapped evaluator always runs.</remarks>
        internal readonly List<string> ResourceTypes;

        /// <summary>Each resource type's declared parameters.</summary>
        internal readonly Dictionary<string, List<GateMapping>> ParameterGroups;

        /// <summary>Creates the routing view of one tool mapping.</summary>
        /// <param name="resourceTypes">Resource types in first-appearance order.</param>
        /// <param name="parameterGroups">Each resource type's declared parameters.</param>
        internal GateRoutes(List<string> resourceTypes, Dictionary<string, List<GateMapping>> parameterGroups)
        {
            ResourceTypes = resourceTypes;
            ParameterGroups = parameterGroups;
        }
    }

    /// <summary>Builds the routing view of a tool's mapping.</summary>
    /// <param name="mapping">The tool's per-parameter declarations.</param>
    /// <returns>Resource types in first-appearance order, each paired with its parameters. Never null.</returns>
    private static GateRoutes BuildRoutes(IReadOnlyList<GateMapping> mapping)
    {
        List<string> resourceTypes = [];
        Dictionary<string, List<GateMapping>> parameterGroups = [];

        foreach (GateMapping declared in mapping)
        {
            // The Tool evaluator runs unconditionally; a Tool declaration in a mapping is a defect in the tool definition.
            if (declared.Resource == GateResourceTypes.Tool)
                continue;

            if (!parameterGroups.TryGetValue(declared.Resource, out List<GateMapping>? group))
            {
                group = [];
                parameterGroups[declared.Resource] = group;
                resourceTypes.Add(declared.Resource);
            }

            group.Add(declared);
        }

        return new GateRoutes(resourceTypes, parameterGroups);
    }

    /// <summary>Runs the evaluation cycle: pipeline, then hold-and-resolve while a hold re-emerges.</summary>
    /// <param name="request">The submitted tool call.</param>
    /// <param name="routes">The routing view of the tool's mapping.</param>
    /// <param name="user">Resolved signed-in user's id, or null when no user is signed in.</param>
    /// <param name="project">Resolved project the call acts within, or null when the stream has none.</param>
    /// <param name="cancellationToken">Cancels the evaluation.</param>
    /// <returns>The final result after the aggregate is no longer a hold. Never null.</returns>
    private async Task<GateResult> EvaluateWithHoldsAsync(
        GateRequest request,
        GateRoutes routes,
        Guid? user,
        Guid? project,
        CancellationToken cancellationToken)
    {
        GateHoldResolution? resolution = null;
        
        IReadOnlyList<GateEvaluatorResult> results = await EvaluateRoutesAsync(
            request, routes, user, project, resolution: null, cancellationToken);

        (GateEvaluatorOutcome outcome, string reason) = Aggregate(results);

        while (outcome == GateEvaluatorOutcome.Hold)
        {
            resolution = await HoldAsync(request, cancellationToken);

            if (resolution.Decision == GateHoldDecision.EndRun)
                return EndRunResult(results, resolution);

            results = await EvaluateRoutesAsync(
                request, routes, user, project, resolution, cancellationToken);
            (outcome, reason) = Aggregate(results);
        }

        return new GateResult(
            outcome == GateEvaluatorOutcome.Deny ? GateOutcome.Deny : GateOutcome.Permit,
            reason,
            results,
            holdResolution: resolution);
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

    /// <summary>Runs every routed evaluator once and returns their results in route order.</summary>
    /// <param name="request">The submitted tool call.</param>
    /// <param name="routes">The routing view of the tool's mapping.</param>
    /// <param name="user">Resolved signed-in user's id, or null when no user is signed in.</param>
    /// <param name="project">Resolved project the call acts within, or null when the stream has none.</param>
    /// <param name="resolution">The hold's resolution on re-evaluation, or null on arrival.</param>
    /// <param name="cancellationToken">Cancels the evaluation.</param>
    /// <returns>One result per evaluator run. Never null.</returns>
    private async Task<IReadOnlyList<GateEvaluatorResult>> EvaluateRoutesAsync(
        GateRequest request,
        GateRoutes routes,
        Guid? user,
        Guid? project,
        GateHoldResolution? resolution,
        CancellationToken cancellationToken)
    {
        List<GateEvaluatorResult> results = [];

        // The Tool evaluator always runs; the constructor guarantees it is registered.
        IGateEvaluator toolEvaluator = _evaluators[GateResourceTypes.Tool];
        results.Add(await toolEvaluator.EvaluateAsync(
            new GateEvaluatorInput(request, [], user, project, resolution), cancellationToken));

        foreach (string resource in routes.ResourceTypes)
        {
            IGateEvaluator evaluator = _evaluators[resource];
            results.Add(await evaluator.EvaluateAsync(
                new GateEvaluatorInput(request, routes.ParameterGroups[resource], user, project, resolution), cancellationToken));
        }

        return results;
    }

    /// <summary>Parks the evaluation until its hold resolves.</summary>
    /// <remarks>
    /// The hold procedure is started with the full request attached; the resolution arrives through
    /// <see cref="ResolveHoldAsync"/> and is routed back by request id. Cancellation abandons the hold: a canceled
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

    /// <summary>Aggregates evaluator results: most strict wins, deny then hold then permit.</summary>
    /// <param name="results">One result per evaluator run.</param>
    /// <returns>The strictest outcome and the reason of the evaluator that produced it. Never null.</returns>
    private static (GateEvaluatorOutcome Outcome, string Reason) Aggregate(IReadOnlyList<GateEvaluatorResult> results)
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

    /// <summary>Builds the result for a call naming a tool the catalog does not know.</summary>
    /// <param name="request">The submitted tool call.</param>
    /// <returns>The deny result. Never null.</returns>
    private static GateResult DenyUnknownTool(GateRequest request) =>
        new(GateOutcome.Deny, $"Unknown tool '{request.ToolName}'.", []);

    /// <summary>Builds the result for a mapping naming a resource type no evaluator covers.</summary>
    /// <remarks>A missing evaluator is a defect in the system, not permission - the call denies loudly.</remarks>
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
            GateOutcome.Deny,
            resolution.Message ?? "The run was ended by the user while the call was held.",
            results,
            endRun: true,
            holdResolution: resolution);
}
