using Spondere.Client.Policy;
using Spondere.Core.Content;

namespace Spondere.Client.Gate;

/// <summary>The path permissions the gate produced for one tool call.</summary>
/// <remarks>
/// A capability checks every path it touches against the envelope before the touch.
/// <para>
/// The envelope is compiled data plus the collaborators each check needs: the rules that govern the call, the zone
/// regions no touch reaches, the compiled deny pattern matcher, and the network policy. A single-path permit compiles to the
/// degenerate scope, where the one covering rule is the whole rule set. One envelope serves one call.
/// </para>
/// <para>
/// The approval stamp covers the paths that produced a hold on this call, and nothing else. At compile the stamped
/// paths fold into the rule cells, so no check consults a separate approval list. The stamp dies with the call: the
/// next call compiles a fresh envelope.
/// </para>
/// </remarks>
internal sealed class GatePathEnvelope
{
    private readonly IPathCanonicalizer _canonicalizer;
    private readonly PathRuleMatcher _pathRuleMatcher;
    private readonly INetworkPathClassifier _networkClassifier;
    private readonly bool _allowNetworkPaths;

    /// <summary>Creates the envelope one call's capabilities apply.</summary>
    /// <param name="rules">The rules that govern the call, canonicalized, with this call's approvals folded in. Cannot be null.</param>
    /// <param name="protectedZones">The zone regions no touch reaches, each with the layer that denied it. Cannot be null.</param>
    /// <param name="denyPatternMatcher">The compiled server deny pattern matcher. Cannot be null.</param>
    /// <param name="allowNetworkPaths">Whether network filesystems are governed by the user's rules rather than refused.</param>
    /// <param name="canonicalizer">The canonicalizer the per-touch check resolves a touched path with. Cannot be null.</param>
    /// <param name="pathRuleMatcher">The matcher the per-touch check resolves a touched path against the rules with. Cannot be null.</param>
    /// <param name="networkClassifier">The classifier that answers whether a touched path lives on a network filesystem. Cannot be null.</param>
    internal GatePathEnvelope(
        IReadOnlyList<PathRule> rules,
        IReadOnlyList<GateProtectedZone> protectedZones,
        DenyPatternMatcher denyPatternMatcher,
        bool allowNetworkPaths,
        IPathCanonicalizer canonicalizer,
        PathRuleMatcher pathRuleMatcher,
        INetworkPathClassifier networkClassifier)
    {
        Rules = rules;
        ProtectedZones = protectedZones;
        DenyPatternMatcher = denyPatternMatcher;
        _allowNetworkPaths = allowNetworkPaths;
        _canonicalizer = canonicalizer;
        _pathRuleMatcher = pathRuleMatcher;
        _networkClassifier = networkClassifier;
    }

    /// <summary>The rules that govern the call, canonicalized.</summary>
    /// <value>Empty when no rule governs the call. Never null.</value>
    internal IReadOnlyList<PathRule> Rules { get; }

    /// <summary>The zone regions no touch reaches, each with the layer that denied it.</summary>
    /// <value>Empty when the policy names no zone. Never null.</value>
    internal IReadOnlyList<GateProtectedZone> ProtectedZones { get; }

    /// <summary>The compiled server deny pattern matcher the per-touch check applies.</summary>
    internal DenyPatternMatcher DenyPatternMatcher { get; }

    /// <summary>Reports one path touch's check outcome.</summary>
    /// <remarks>
    /// The touched path is canonicalized before it is matched, so a tool that builds a path by hand is checked on the
    /// path it reaches. The checks run in order, and the first one that match decide the check outcome.
    /// </remarks>
    /// <param name="path">The path being touched.</param>
    /// <param name="gatePathAction">The action the touch performs.</param>
    /// <returns>Permitted, or the denial state.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="gatePathAction"/> is a dual-path action.</exception>
    internal GatePathCheckOutcome Check(string path, GatePathAction gatePathAction)
    {
        string canonicalPath = _canonicalizer.Canonicalize(path);

        if (ProtectedPathsChecker.IsProtectedPath(
                canonicalPath, ProtectedZones, DenyPatternMatcher,
                _networkClassifier, _allowNetworkPaths))
            return GatePathCheckOutcome.Hidden;

        PathRule? rule = _pathRuleMatcher.FindMostSpecificRule(Rules, canonicalPath);

        if (rule is null)
            return GatePathCheckOutcome.DeniedByUserPolicy;

        PolicyRuleType cell = PathRuleMapper.GetAccessLevelPolicyRule(rule, PathRuleMapper.ActionToAccessLevel(gatePathAction));

        return cell == PolicyRuleType.Allow
            ? GatePathCheckOutcome.Permitted
            : GatePathCheckOutcome.DeniedByUserPolicy;
    }
}
