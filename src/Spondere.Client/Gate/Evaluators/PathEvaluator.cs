using Spondere.Abstractions.Tools;
using Spondere.Client.Configuration;
using Spondere.Client.Policy;
using Spondere.Core.Content;

namespace Spondere.Client.Gate;

/// <summary>The evaluator for resource type Path: everything that touches the filesystem decides here.</summary>
/// <remarks>
/// Runs the path pipeline over the paths a call's declarations name: resolve, then permit/deny. The path evaluator
/// runs neither the supervision stage nor the consume stage; supervision belongs to the gate core, and budget is the
/// Tool evaluator's stage.
/// <para>
/// Every declared path is resolved to its canonical form before any rule is read, and the project's rules are
/// canonicalized once for the whole evaluation. The order then runs per path: the network floor, the zones, the
/// server deny patterns, the user rules, and default deny. On permit the evaluator compiles the envelope and returns
/// it as its pathEnvelope; a scope call compiles the rules that govern its root, and a single-path call compiles the one
/// rule that covers its path.
/// </para>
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
    public string ResourceType => GateResourceTypes.Path;

    /// <inheritdoc/>
    /// <remarks>
    /// The stages run in order: resolve, then permit/deny. The consume stage does not run.
    /// <para>
    /// On re-evaluation the attached resolution is read first: a deny decision denies, and an approval folds the Hitl
    /// cells of the paths that held to allow. The permit/deny stage always re-evaluates the current policy, so a
    /// denial that appeared while the hold was open wins over the approval.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">A declaration names an action the Path vocabulary does not know.</exception>
    public Task<GateEvaluatorResult> EvaluateAsync(GateEvaluatorInput input, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (input.HoldResolution?.Decision == GateHoldDecision.Deny)
            return Task.FromResult(Deny("The user denied the call."));

        if (!TryResolveCanonicalPaths(input, out IReadOnlyList<(ToolParameterDeclaration Declaration, string CanonicalPath)> resolved, out string? unresolvedParameter))
        {
            return Task.FromResult(Deny(
                $"The call does not name a path for the declared parameter '{unresolvedParameter}'."));
        }

        return Task.FromResult(EvaluateAllResolvedPaths(input, resolved));
    }

    /// <summary>Resolves every declared path to its canonical form.</summary>
    /// <remarks>Runs before any rule is read, so every later stage matches canonical paths only.</remarks>
    /// <param name="input">The request context and the declarations for this resource type.</param>
    /// <param name="resolved">One entry per declaration, in declaration order: the declaration and its canonical path.</param>
    /// <param name="unresolvedParameter">The declared parameter whose argument is missing or is not a path, when resolution fails.</param>
    /// <returns>True when every declared path resolved; false when one argument is missing or is not a string.</returns>
    private bool TryResolveCanonicalPaths(
        GateEvaluatorInput input,
        out IReadOnlyList<(ToolParameterDeclaration Declaration, string CanonicalPath)> resolved,
        out string? unresolvedParameter)
    {
        List<(ToolParameterDeclaration Declaration, string CanonicalPath)> paths = [];

        foreach (ToolParameterDeclaration declaration in input.Declarations)
        {
            if (!input.Request.Arguments.TryGetValue(declaration.ParameterName, out object? argument)
                || argument is not string path)
            {
                resolved = [];
                unresolvedParameter = declaration.ParameterName;
                return false;
            }

            paths.Add((declaration, _canonicalizer.Canonicalize(path)));
        }

        resolved = paths;
        unresolvedParameter = null;
        return true;
    }

    /// <summary>Runs the evaluation order over every resolved path and compiles the envelope.</summary>
    /// <remarks>
    /// The order: the network floor, the zones, the server deny patterns, the user rules, and default deny. A floor
    /// answer is reported without naming the floor, because a hidden denial must not be reported. The result carries
    /// the compiled envelope when the stage permits.
    /// </remarks>
    /// <param name="input">The request context and the declarations for this resource type.</param>
    /// <param name="resolvedPaths">One entry per declaration, each with its canonical path.</param>
    /// <returns>The stage's result. Never null.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A declaration names an action the Path vocabulary does not know.</exception>
    private GateEvaluatorResult EvaluateAllResolvedPaths(
        GateEvaluatorInput input,
        IReadOnlyList<(ToolParameterDeclaration Declaration, string CanonicalPath)> resolvedPaths)
    {
        IReadOnlyList<PathRule> rules = CanonicalizeProjectRulesPaths(input.Policy.FsRules);
        IReadOnlyList<GateProtectedZone> exclusions = BuildProtectedZonesExclusions(input.Policy.ProtectedZones);
        DenyPatternMatcher denyPatternMatcher = new(input.Policy.ServerDenyPatterns, _canonicalizer);

        IReadOnlyList<PathRule> governing = StampApprovedHeldPaths(
            rules, resolvedPaths, input.HoldResolution);

        foreach ((ToolParameterDeclaration declaration, string canonicalPath) in resolvedPaths)
        {
            if (!PathRuleMapper.TryGetAccessLevel(declaration.Action!, out PathAccessLevel accessLevel))
            {
                return Deny(
                    $"The declaration for parameter '{declaration.ParameterName}' names an action the Path vocabulary does not know.");
            }

            if (ProtectedPathsChecker.IsProtectedPath(
                    canonicalPath, exclusions, denyPatternMatcher, _networkClassifier, _settings.AllowNetworkPaths))
                return Deny("The path is not available.");


            PathRule? rule = _ruleMatcher.FindMostSpecificRule(governing, canonicalPath);

            if (rule is null)
                return Deny("No rule permits the path.");

            PolicyRuleType levelPolicyRule = PathRuleMapper.GetAccessLevelPolicyRule(rule, accessLevel);

            if (levelPolicyRule == PolicyRuleType.Deny)
                return Deny($"The path rules deny the path: {resolvedPaths}");

            if (levelPolicyRule == PolicyRuleType.Hitl)
                return Hold($"The path requires approval: {resolvedPaths}");
        }

        GatePathEnvelope envelope = CompileEnvelope(resolvedPaths, governing, exclusions, denyPatternMatcher);

        return new GateEvaluatorResult(
            ResourceType, GateEvaluatorOutcome.Permit, "The path evaluator permitted the call.", pathEnvelope: envelope);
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

        foreach ((ToolParameterDeclaration toolParamDeclaration, string canonicalPath) in resolved)
        {
            IReadOnlyList<PathRule> rulesFromDeclarations = _ruleMatcher.RulesInScope(governingRules, canonicalPath);

            foreach (PathRule rule in rulesFromDeclarations)
                envelopeRules[rule.Path] = rule;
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
            if (!PathRuleMapper.TryGetAccessLevel(declaration.Action!, out PathAccessLevel accessLevel))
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

    /// <summary>Answers whether the attached resolution approves the call.</summary>
    /// <param name="resolution">The hold's resolution on re-evaluation, or null on arrival.</param>
    /// <returns>True when the resolution approves this call or the stream.</returns>
    private static bool IsHoldApproved(GateHoldResolution? resolution)
        => resolution?.Decision is GateHoldDecision.Approve or GateHoldDecision.ApproveStream;

    /// <summary>Finds the one rule that covers a path.</summary>
    /// <param name="rules">The project's rules, canonical.</param>
    /// <param name="canonicalPath">The canonical path being covered.</param>
    /// <returns>The covering rule as a one-entry list, or an empty list when no rule covers the path. Never null.</returns>
    private IReadOnlyList<PathRule> SingleCoveringRule(IReadOnlyList<PathRule> rules, string canonicalPath)
        => _ruleMatcher.FindMostSpecificRule(rules, canonicalPath) is { } rule ? [rule] : [];

    /// <summary>Canonicalizes a project's rules.</summary>
    /// <param name="rules">The rules as stored.</param>
    /// <returns>The rules with canonical paths. Never null.</returns>
    private IReadOnlyList<PathRule> CanonicalizeProjectRulesPaths(IReadOnlyList<PathRule> rules)
        => [.. rules.Select(rule => new PathRule(
            _canonicalizer.Canonicalize(rule.Path),
            rule.IncludeSubfolders,
            rule.ReadType,
            rule.WriteType))];

    /// <summary>Builds the zone regions no touch reaches.</summary>
    /// <param name="zones">The zone paths as the policy states them.</param>
    /// <returns>One exclusion per zone, canonical. Never null.</returns>
    private IReadOnlyList<GateProtectedZone> BuildProtectedZonesExclusions(PolicyZones zones) =>
    [
        new(_canonicalizer.Canonicalize(zones.SecretsRoot), GateProtectedZoneType.SecretsZone),
        new(_canonicalizer.Canonicalize(zones.SafetyConfigRoot), GateProtectedZoneType.SafetyConfigZone),
        new(_canonicalizer.Canonicalize(zones.PolicyRoot), GateProtectedZoneType.PolicyFolder),
    ];

    /// <summary>Builds a deny result for this evaluator.</summary>
    /// <param name="reason">Human-readable reason.</param>
    /// <returns>The result. Never null.</returns>
    private GateEvaluatorResult Deny(string reason)
        => new(ResourceType, GateEvaluatorOutcome.Deny, reason);

    /// <summary>Builds a hold result for this evaluator.</summary>
    /// <param name="reason">Human-readable reason.</param>
    /// <returns>The result. Never null.</returns>
    private GateEvaluatorResult Hold(string reason)
        => new(ResourceType, GateEvaluatorOutcome.Hold, reason);
}
