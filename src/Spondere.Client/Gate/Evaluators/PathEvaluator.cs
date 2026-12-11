using Spondere.Abstractions.Gate;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Policy;
using Spondere.Abstractions.Tools;
using Spondere.Client.Configuration;
using Spondere.Client.Policy;
using Spondere.Core.Content;
using Spondere.Core.Policy;

namespace Spondere.Client.Gate;

/// <summary>The evaluator for resource type Path: everything action that touches the filesystem pass through this evaluator.</summary>
/// <remarks>
/// Every declared path is resolved to its canonical form before any rule is read, and the project's rules are
/// canonicalized once for the whole evaluation. The order then runs per path: the network guard, the protected zones, the
/// server deny patterns, the user rules, and default deny for path with no defined governing rule.
/// On permit the evaluator compiles and returns the envelope
/// </remarks>
internal sealed class PathEvaluator : IGateEvaluator
{
    private readonly IPathCanonicalizer _canonicalizer;
    private readonly PathRuleMatcher _ruleMatcher;
    private readonly INetworkPathClassifier _networkClassifier;
    private readonly ClientSettings _settings;

    /// <summary>Creates the path evaluator over the shared path-policy core.</summary>
    /// <param name="canonicalizer">The canonicalizer that produces the form every path is matched in.</param>
    /// <param name="ruleMatcher">The ruleMatcher that resolves a path against the project's rules.</param>
    /// <param name="networkClassifier">The classifier that answers whether a path lives on a network filesystem.</param>
    /// <param name="settings">The client's configuration, which carries the network path setting.</param>
    internal PathEvaluator(
        IPathCanonicalizer canonicalizer,
        PathRuleMatcher ruleMatcher,
        INetworkPathClassifier networkClassifier,
        ClientSettings settings)
    {
        _canonicalizer = canonicalizer;
        _ruleMatcher = ruleMatcher;
        _networkClassifier = networkClassifier;
        _settings = settings;
    }

    /// <inheritdoc/>
    public string ResourceType => ResourceTypes.Path;

    /// <inheritdoc/>
    /// <remarks>
    /// The stages run in order: resolve, then permit/deny. The consume stage does not run.
    /// <para>
    /// On re-evaluation the attached resolution is read first: a deny decision denies, and an approval folds the Hitl
    /// cells of the paths that held to allow. The permit/deny stage always re-evaluates the current policy, so a
    /// denial that appeared while the hold was open wins over the approval.
    /// </para>
    /// </remarks>
    /// <remarks>A declaration that names an action the Path vocabulary does not know produces a deny result, not an exception.</remarks>
    public async Task<GateEvaluatorResult> EvaluateAsync(GateEvaluatorInput input, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            if (input.HoldResolution?.Decision == GateHoldDecision.Deny)
                return GateEvaluatorResult.Deny(ResourceType, "The user denied the call.");

            var resolved = ResolveCanonicalPaths(input);

            IReadOnlyList<PathRule> rules = CanonicalizeProjectRulesPaths(input.Policy.FsRules);
            IReadOnlyList<GateProtectedZone> exclusions = BuildProtectedZonesExclusions(input.Policy.ProtectedZones);
            DenyPatternMatcher denyPatternMatcher = new(input.Policy.ServerDenyPatterns, _canonicalizer);

            IReadOnlyList<PathRule> governing = StampApprovedHeldPaths(
                rules, resolved, input.HoldResolution);

            foreach ((ToolParameterDeclaration declaration, string canonicalPath) in resolved)
            {
                if (!PathRuleMapper.TryParseAccessLevel(declaration.Action!, out PathAccessLevel accessLevel))
                    return GateEvaluatorResult.Deny(ResourceType, $"The declaration for parameter '{declaration.ParameterName}' names an action that is not Read or Write.");

                if (ProtectedPathsChecker.IsProtectedPath(
                        canonicalPath, exclusions, denyPatternMatcher, _networkClassifier, _settings.AllowNetworkPaths))
                    return GateEvaluatorResult.Deny(ResourceType, "The path is not available.");

                PathRule? rule = _ruleMatcher.FindMostSpecificRule(governing, canonicalPath);

                if (rule is null)
                    return GateEvaluatorResult.Deny(ResourceType, $"No rule permits the path '{canonicalPath}', access denied.");

                PolicyRuleType levelPolicyRule = PathRuleMapper.GetAccessLevelPolicyRule(rule, accessLevel);

                if (levelPolicyRule == PolicyRuleType.Deny)
                    return GateEvaluatorResult.Deny(ResourceType, $"The path rules deny the path: {DescribePaths(resolved)}");

                if (levelPolicyRule == PolicyRuleType.Hitl)
                    return GateEvaluatorResult.Hold(ResourceType, $"The path requires approval: {DescribePaths(resolved)}", GateHoldType.Supervision);
            }

            GatePathEnvelope envelope = CompileEnvelope(resolved, governing, exclusions, denyPatternMatcher);

            return GateEvaluatorResult.Permit(ResourceType, "The path evaluator permitted the call.", envelope: envelope);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            return GateEvaluatorResult.Deny(ResourceType, $"The path evaluator encountered an error: {exception.Message}");
        }
    }

    /// <summary>Resolves every declared path that has a provided argument to its canonical form.</summary>
    /// <remarks>Runs before any rule is read, so every later stage matches canonical paths only. Declarations whose argument was omitted are skipped.</remarks>
    /// <param name="input">The request context and the declarations for this resource type.</param>
    /// <returns>One entry per declaration with a provided argument, in declaration order. Empty when every path argument was omitted.</returns>
    private IReadOnlyList<(ToolParameterDeclaration Declaration, string CanonicalPath)> ResolveCanonicalPaths(
        GateEvaluatorInput input)
    {
        List<(ToolParameterDeclaration Declaration, string CanonicalPath)> paths = [];

        foreach (ToolParameterDeclaration declaration in input.Declarations)
        {
            if (!input.Request.Arguments.TryGetValue(declaration.ParameterName, out object? argValue))
                continue;

            string path = (string)argValue;
            paths.Add((declaration, _canonicalizer.Canonicalize(path)));
        }

        return paths;
    }

    /// <summary>Compiles the envelope the call's capabilities check every touch against.</summary>
    /// <remarks>
    /// The envelope carries the rules that govern the call: a scope declaration contributes the rules covering its
    /// root and the rules under it, and a single-path declaration contributes the one rule that covers its path.
    /// </remarks>
    /// <param name="input">The request context and the declarations for this resource type.</param>
    /// <param name="resolved">One entry per declaration, each with its canonical path.</param>
    /// <param name="governingRules">The rules that govern the call, canonical, with this call's approvals folded in.</param>
    /// <param name="protectedZones">The zone regions, canonical.</param>
    /// <param name="denyPatternMatcher">The compiled deny pattern matcher the envelope carries. Cannot be null.</param>
    /// <returns>The compiled envelope. Never null.</returns>
    private GatePathEnvelope CompileEnvelope(
        IReadOnlyList<(ToolParameterDeclaration Declaration, string CanonicalPath)> resolved,
        IReadOnlyList<PathRule> governingRules,
        IReadOnlyList<GateProtectedZone> protectedZones,
        DenyPatternMatcher denyPatternMatcher)
    {
        Dictionary<string, PathRule> envelopeRules = new(StringComparer.Ordinal);

        if (resolved.Count == 0)
        {
            // No path argument was provided; include every governing rule so ListRootsAsync can report the available roots.
            foreach (PathRule rule in governingRules)
                envelopeRules[rule.Path] = rule;
        }
        else
        {
            foreach ((ToolParameterDeclaration toolParamDeclaration, string canonicalPath) in resolved)
            {
                IReadOnlyList<PathRule> rulesFromDeclarations = _ruleMatcher.RulesInScope(governingRules, canonicalPath);

                foreach (PathRule rule in rulesFromDeclarations)
                    envelopeRules[rule.Path] = rule;
            }
        }

        return new GatePathEnvelope(
            [.. envelopeRules.Values],
            protectedZones,
            denyPatternMatcher,
            _settings.AllowNetworkPaths,
            _canonicalizer,
            _ruleMatcher,
            _networkClassifier);
    }

    /// <summary>Folds this call's approvals into the rule cells.</summary>
    /// <remarks>
    /// An approval covers exactly the paths that produced the hold. The access level the declaration names folds:
    /// a cell that reads Hitl is folded to Allow. A cell that reads Deny is never folded: a denial that
    /// appeared while the hold was open wins over the approval. Without an approval the rules are returned unchanged.
    /// </remarks>
    /// <param name="rules">The project's rules, canonical.</param>
    /// <param name="resolved">One entry per declaration, each with its canonical path.</param>
    /// <param name="holdResolution">The hold's resolution on re-evaluation, or null on arrival.</param>
    /// <returns>The rules the envelope carries. Never null.</returns>
    private IReadOnlyList<PathRule> StampApprovedHeldPaths(
        IReadOnlyList<PathRule> rules,
        IReadOnlyList<(ToolParameterDeclaration Declaration, string CanonicalPath)> resolved,
        GateHoldResolution? holdResolution)
    {
        if (!IsHoldApproved(holdResolution))
            return rules;

        Dictionary<string, PathRule> ruleForStampingByPath = rules.ToDictionary(rule => rule.Path, StringComparer.Ordinal);

        foreach ((ToolParameterDeclaration declaration, string canonicalPath) in resolved)
        {
            if (!PathRuleMapper.TryParseAccessLevel(declaration.Action!, out PathAccessLevel accessLevel))
                continue;

            PathRule? matchedRule = _ruleMatcher.FindMostSpecificRule(rules, canonicalPath);

            if (matchedRule is null)
                continue;

            PathRule stamped = ruleForStampingByPath[matchedRule.Path];

            if (PathRuleMapper.GetAccessLevelPolicyRule(stamped, accessLevel) != PolicyRuleType.Hitl)
                continue;

            stamped = new PathRule(
                stamped.Path,
                stamped.IncludeSubfolders,
                accessLevel == PathAccessLevel.Read ? PolicyRuleType.Allow : stamped.ReadType,
                accessLevel == PathAccessLevel.Write ? PolicyRuleType.Allow : stamped.WriteType);

            ruleForStampingByPath[matchedRule.Path] = stamped;
        }

        return [.. ruleForStampingByPath.Values];
    }

    /// <inheritdoc/>
    public void CleanupRun(string runId)
    {
        // No per-run state.
    }

    /// <summary>Formats the resolved paths for a message the user reads.</summary>
    /// <remarks>One path, or a comma-separated list when the call declares more than one. Never the collection's type name.</remarks>
    private static string DescribePaths(IReadOnlyList<(ToolParameterDeclaration Declaration, string CanonicalPath)> resolved)
        => string.Join(", ", resolved.Select(item => item.CanonicalPath));

    private static bool IsHoldApproved(GateHoldResolution? resolution)
        => resolution?.Decision is GateHoldDecision.Approve or GateHoldDecision.ApproveStream;

    /// <summary>Canonicalizes the paths in a set of path rules.</summary>
    /// <param name="rules">The rules as stored.</param>
    /// <returns>A copy of the  rules with canonical paths.</returns>
    private IReadOnlyList<PathRule> CanonicalizeProjectRulesPaths(IReadOnlyList<PathRule> rules)
        => [.. rules.Select(rule => new PathRule(
            _canonicalizer.Canonicalize(rule.Path),
            rule.IncludeSubfolders,
            rule.ReadType,
            rule.WriteType))];

    /// <summary>Builds a set of protected zone</summary>
    /// <param name="zones">The zone paths.</param>
    /// <returns>One exclusion per zone with canonical paths</returns>
    private IReadOnlyList<GateProtectedZone> BuildProtectedZonesExclusions(PolicyZones zones) =>
    [
        new(_canonicalizer.Canonicalize(zones.SecretsRoot), GateProtectedZoneType.SecretsZone),
        new(_canonicalizer.Canonicalize(zones.SafetyConfigRoot), GateProtectedZoneType.SafetyConfigZone),
        new(_canonicalizer.Canonicalize(zones.PolicyRoot), GateProtectedZoneType.PolicyFolder),
    ];
}
