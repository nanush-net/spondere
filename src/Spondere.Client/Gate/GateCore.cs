using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using Spondere.Abstractions.Capabilities.ToolCalls;
using Spondere.Abstractions.Gate;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Tools;
using Spondere.Abstractions.Types.Resources;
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
internal sealed class GateCore : IGate, IGateHoldResolver
{
    private readonly IReadOnlyDictionary<string, IGateEvaluator> _evaluators;
    private readonly IPolicyProvider _policyProvider;
    private readonly Func<Guid?> _userId;
    private readonly Func<string, Task<string?>> _projectId;
    private readonly IGateHoldNotifier _holdNotifier;
    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, TaskCompletionSource<GateHoldResolution>> _completions = [];

    /// <summary>Creates the gate over its evaluators and resolver seams.</summary>
    /// <param name="evaluators">One evaluator per resource type. The composition fails without the Tool evaluator. A duplicate resource type fails the composition.</param>
    /// <param name="policyProvider">Gathers the policy bundle the evaluators read.</param>
    /// <param name="userId">Resolved signed-in user's id, or null when no user is signed in.</param>
    /// <param name="projectId">Resolves a stream id to the project the stream acts within, or null when the stream has none.</param>
    /// <param name="holdNotifier">Surfaces a held request to the user and tracks it until it resolves.</param>
    internal GateCore(
        IEnumerable<IGateEvaluator> evaluators,
        IPolicyProvider policyProvider,
        Func<Guid?> userId,
        Func<string, Task<string?>> projectId,
        IGateHoldNotifier holdNotifier)
    {
        _evaluators = BuildEvaluatorByResource(evaluators);
        _policyProvider = policyProvider;
        _userId = userId;
        _projectId = projectId;
        _holdNotifier = holdNotifier;
    }

    /// <inheritdoc/>
    public async Task<GateResult> EvaluateAsync(GateRequest request, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<string, IReadOnlyList<ToolParameterDeclaration>> declarationsByResource =
            BuildDeclarationsByResource(request.Declarations);

        foreach (string resource in declarationsByResource.Keys)
            if (!_evaluators.ContainsKey(resource)) return DenyUnregisteredResource(request, resource);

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

        GateHoldResolution? resolution = null;

        IReadOnlyList<GateEvaluatorResult> results =
            await RunEvaluatorsAsync(request, declarationsByResource, user, project, policy, resolution: null, cancellationToken);
        (GateEvaluatorOutcome outcome, string reason, GateHoldType? holdType, GateBudgetHold? budget) = PickStrictestOutcome(results);

        while (outcome == GateEvaluatorOutcome.Hold)
        {
            resolution = await HoldAsync(request, reason, holdType!.Value, budget, cancellationToken);

            if (resolution.Decision == GateHoldDecision.EndRun)
                return EndRunResult(results, resolution.Message ?? "The user ended the run at the gate supervision request.", resolution);

            results = await RunEvaluatorsAsync(request, declarationsByResource, user, project, policy, resolution, cancellationToken);
            (outcome, reason, holdType, budget) = PickStrictestOutcome(results);
        }

        if (outcome == GateEvaluatorOutcome.EndRun)
            return EndRunResult(results, reason, resolution);

        return new GateResult(
            outcome == GateEvaluatorOutcome.Deny ? GateOutcome.Deny : GateOutcome.Permit,
            reason,
            results,
            holdResolution: resolution,
            envelope: outcome == GateEvaluatorOutcome.Permit ? GetPathEnvelope(results) : null);
    }

    /// <summary>Groups a tool's declared parameters by resource type.</summary>
    /// <param name="declarations">The tool's per-parameter declarations.</param>
    /// <returns>Each resource type with its declared parameters. Never null.</returns>
    private static IReadOnlyDictionary<string, IReadOnlyList<ToolParameterDeclaration>> BuildDeclarationsByResource(
        IReadOnlyList<ToolParameterDeclaration>? declarations)
    {
        if (declarations == null) return new ConcurrentDictionary<string, IReadOnlyList<ToolParameterDeclaration>>();

        Dictionary<string, List<ToolParameterDeclaration>> groups = new(StringComparer.Ordinal);

        foreach (ToolParameterDeclaration declared in declarations)
        {
            foreach (ToolParameterDeclaration leaf in CollectLeafDeclarations(declared))
            {
                // The Tool evaluator runs unconditionally; a Tool declaration in a tool definition is a defect.
                if (leaf.Resource is null or ResourceTypes.Tool)
                    continue;

                if (!groups.TryGetValue(leaf.Resource, out List<ToolParameterDeclaration>? group))
                {
                    group = [];
                    groups[leaf.Resource] = group;
                }

                group.Add(leaf);
            }
        }

        return groups.ToDictionary(
            group => group.Key,
            group => (IReadOnlyList<ToolParameterDeclaration>)group.Value,
            StringComparer.Ordinal);
    }

    /// <summary>Expands a parameter declaration into its leaf declarations.</summary>
    /// <remarks>
    /// A declaration with children expands to its children, recursively. A declaration without children is a
    /// leaf. The gate evaluates leaves only; an array parameter carries no resource of its own.
    /// </remarks>
    /// <param name="declaration">The declaration to expand.</param>
    /// <returns>The leaf declarations, in declaration order.</returns>
    private static IEnumerable<ToolParameterDeclaration> CollectLeafDeclarations(ToolParameterDeclaration declaration)
    {
        if (declaration.Children is not { Count: > 0 } children)
        {
            yield return declaration;
            yield break;
        }

        foreach (ToolParameterDeclaration child in children)
            foreach (ToolParameterDeclaration leaf in CollectLeafDeclarations(child))
                yield return leaf;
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
        string key = runId.ToString();

        foreach (IGateEvaluator evaluator in _evaluators.Values)
            evaluator.CleanupRun(key);
    }

    /// <inheritdoc cref="IGate.ResolveHoldAsync"/>
    /// <remarks>Implements both the internal <see cref="IGate"/> and the public <see cref="IGateHoldResolver"/>; both deliver to the same parked evaluation.</remarks>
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
        IGateEvaluator toolEvaluator = _evaluators[ResourceTypes.Tool];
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
    /// The hold procedure is started with the payload built from the request; the resolution arrives through
    /// <see cref="ResolveHoldAsync"/> and is delivered back by request id. Cancellation abandons the hold: a canceled
    /// evaluation is denied, never auto-approved.
    /// </remarks>
    /// <param name="request">The submitted tool call the hold carries.</param>
    /// <param name="reason">Why the gate held the call, from the strictest evaluator.</param>
    /// <param name="holdType">The kind of hold, from the strictest evaluator.</param>
    /// <param name="budget">The budget usage of the channel that tripped, for a budget-exhaustion hold; null otherwise.</param>
    /// <param name="cancellationToken">Cancels the parked evaluation.</param>
    /// <returns>The user's resolution. Never null.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled while parked.</exception>
    private async Task<GateHoldResolution> HoldAsync(GateRequest request, string reason, GateHoldType holdType, GateBudgetHold? budget, CancellationToken cancellationToken)
    {
        TaskCompletionSource<GateHoldResolution> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        lock (_gate)
            _completions[request.RequestId] = completion;

        try
        {
            GateHoldPayload payload = BuildHoldPayload(request, reason, holdType, budget);
            await _holdNotifier.StartHoldAsync(payload, cancellationToken);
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

            _holdNotifier.ClearHold(request.RequestId);
        }
    }

    /// <summary>Builds the hold payload from the request, declarations, and hold reason.</summary>
    /// <remarks>
    /// Humanizes parameter names and the trigger action for the UI. The trigger parameter is the first declared
    /// parameter that carries a resource and action.
    /// </remarks>
    /// <param name="request">The submitted tool call.</param>
    /// <param name="reason">Why the gate held the call.</param>
    /// <param name="holdType">The kind of hold, which determines which controls the UI shows.</param>
    /// <param name="budget">The budget usage of the channel that tripped, for a budget-exhaustion hold; null otherwise.</param>
    /// <returns>The payload, ready for the UI to render.</returns>
    private static GateHoldPayload BuildHoldPayload(GateRequest request, string reason, GateHoldType holdType, GateBudgetHold? budget)
    {
        List<GateHoldArgument> arguments = [];
        string? triggerAction = null;
        string? triggerResource = null;

        if (request.Declarations is not null)
        {
            foreach (ToolParameterDeclaration declaration in request.Declarations)
            {
                bool isTrigger = declaration.Resource is not null && declaration.Action is not null;

                if (isTrigger && triggerAction is null)
                {
                    triggerAction = Humanize(declaration.Action!);
                    triggerResource = declaration.Resource;
                }

                string label = Humanize(declaration.ParameterName);
                string value = request.Arguments.TryGetValue(declaration.ParameterName, out object? argValue)
                    ? argValue?.ToString() ?? ""
                    : "";

                arguments.Add(new GateHoldArgument(label, value, isTrigger));
            }
        }

        return new GateHoldPayload(
            request.RequestId,
            request.StreamId,
            holdType,
            request.ToolDisplayName,
            reason,
            triggerAction,
            triggerResource,
            arguments,
            budget);
    }

    /// <summary>Converts a snake_case or lowercase identifier to Title Case for the UI.</summary>
    /// <param name="identifier">The identifier to humanize.</param>
    /// <returns>Humanized text ("start_line" becomes "Start Line").</returns>
    private static string Humanize(string identifier)
    {
        TextInfo textInfo = CultureInfo.InvariantCulture.TextInfo;
        string spaced = identifier.Replace('_', ' ');
        return textInfo.ToTitleCase(spaced.ToLowerInvariant());
    }

    private static Dictionary<string, IGateEvaluator> BuildEvaluatorByResource(IEnumerable<IGateEvaluator> evaluators)
    {
        Dictionary<string, IGateEvaluator> evaluatorByResource = new(StringComparer.OrdinalIgnoreCase);

        foreach (IGateEvaluator evaluator in evaluators)
        {
            if (!evaluatorByResource.TryAdd(evaluator.ResourceType, evaluator))
                throw new ArgumentException(
                    $"A gate evaluator for resource type '{evaluator.ResourceType}' is already registered.",
                    nameof(evaluators));
        }

        if (!evaluatorByResource.ContainsKey(ResourceTypes.Tool))
            throw new InvalidOperationException(
                "The gate requires a Tool evaluator; the composition is incomplete.");
        return evaluatorByResource;
    }

    /// <summary>Picks the strictest outcome and its reason: deny, then hold, then permit.</summary>
    /// <param name="results">One result per evaluator run.</param>
    /// <returns>The strictest outcome, its reason, its hold type and budget details (null when not a hold). Never null.</returns>
    private static (GateEvaluatorOutcome Outcome, string Reason, GateHoldType? HoldType, GateBudgetHold? Budget) PickStrictestOutcome(IReadOnlyList<GateEvaluatorResult> results)
    {
        foreach (GateEvaluatorResult result in results)
        {
            if (result.Outcome == GateEvaluatorOutcome.EndRun)
                return (GateEvaluatorOutcome.EndRun, result.Reason, null, null);
        }

        foreach (GateEvaluatorResult result in results)
        {
            if (result.Outcome == GateEvaluatorOutcome.Deny)
                return (GateEvaluatorOutcome.Deny, result.Reason, null, null);
        }

        foreach (GateEvaluatorResult result in results)
        {
            if (result.Outcome == GateEvaluatorOutcome.Hold)
                return (GateEvaluatorOutcome.Hold, result.Reason, result.HoldType, result.Budget);
        }

        return (GateEvaluatorOutcome.Permit, "All evaluators permitted the call.", null, null);
    }

    private static GateResult DenyNoUser() =>
        new(GateOutcome.Deny, "No user is signed in.", []);

    private static GateResult DenyNoProject() =>
        new(GateOutcome.Deny, "The stream does not resolve to a project.", []);

    private static GateResult DenyPolicyUnavailable(Exception exception) =>
        new(GateOutcome.Deny, $"The policy could not be gathered: {exception.Message}", []);

    private static GateResult DenyUnregisteredResource(GateRequest request, string resource) =>
        new(GateOutcome.Deny, $"No evaluator is registered for resource type '{resource}', declared by tool '{request.ToolName}'.", []);

    private static GateResult EndRunResult(IReadOnlyList<GateEvaluatorResult> results, string reason, GateHoldResolution? resolution = null) =>
        new(
            GateOutcome.EndRun,
            reason,
            results,
            holdResolution: resolution);
}
