namespace Spondere.Client.Gate;

/// <summary>Applies the floor checks that refuse a path before any rule is read.</summary>
/// <remarks>
/// The protected paths are the layers above the user's own rules: the network policy, the protected zones, and the
/// server deny patterns.
/// <para>
/// The evaluator's order and the envelope's per-touch check both call this. Every path
/// reaching it is canonical, and every zone path it is given is canonical too.
/// </para>
/// </remarks>
internal static class ProtectedPathsChecker
{
    /// <summary>Check if the provided canonical path is or inside one of the protected paths</summary>
    /// <param name="canonicalPath">The canonical path being checked.</param>
    /// <param name="protectedZones">The zone regions, canonical. Cannot be null.</param>
    /// <param name="denyPatternMatcher">The compiled server deny pattern matcher. Cannot be null.</param>
    /// <param name="networkClassifier">The classifier the network policy reads. Cannot be null.</param>
    /// <param name="allowNetworkPaths">Whether the user's rules govern network filesystems instead of the floor refusing them.</param>
    /// <returns>True when a path is in a protected zone</returns>
    internal static bool IsProtectedPath(
        string canonicalPath,
        IReadOnlyList<GateProtectedZone> protectedZones,
        DenyPatternMatcher denyPatternMatcher,
        INetworkPathClassifier networkClassifier,
        bool allowNetworkPaths)
    {
        if (!allowNetworkPaths && networkClassifier.IsNetworkPath(canonicalPath))
            return true;

        foreach (GateProtectedZone protectedZone in protectedZones)
        {
            if (PathRuleMatcher.ContainsPath(protectedZone.Path, canonicalPath, true))
                return true;
        }

        return denyPatternMatcher.IsDeniedPath(canonicalPath);
    }
}
