using Spondere.Client.Policy;

namespace Spondere.Client.Gate;

/// <summary>Matches canonical paths against a project's filesystem rules.</summary>
/// <remarks>
/// The mechanics the evaluation order drives: which rule covers a path, and which of several covering rules wins.
/// One matcher serves the evaluator's single-path check, the envelope compile, and the envelope's per-touch check,
/// so the coverage and specificity rules exist once.
/// <para>
/// Rule identity is the path, so at most one rule covers a target at the deepest covering path and there are no
/// ties. Matching reads the rule cells as written; it enforces no relation between a rule's read cell and its
/// write cell.
/// </para>
/// </remarks>
internal sealed class PathRuleMatcher
{
    /// <summary>Finds the rule a path resolves to.</summary>
    /// <remarks>
    /// The most specific covering rule wins: the deepest rule whose path equals the target, or whose path is an
    /// ancestor of the target and which includes subfolders. The caller reads the returned rule's cell for its own
    /// axis.
    /// </remarks>
    /// <param name="rules">The project's rules, canonicalized.</param>
    /// <param name="canonicalPath">The canonical path being checked.</param>
    /// <returns>The most specific covering rule, or null when no rule covers the path.</returns>
    internal PathRule? FindMostSpecificRule(IReadOnlyList<PathRule> rules, string canonicalPath)
    {
        PathRule? winner = null;

        foreach (PathRule rule in rules)
        {
            if (!ContainsPath(rule.Path, canonicalPath, rule.IncludeSubfolders))
                continue;

            if (winner is null || rule.Path.Length > winner.Path.Length)
                winner = rule;
        }

        return winner;
    }

    /// <summary>Selects the rules that govern a scope.</summary>
    /// <remarks>
    /// The selection is the rules covering the root and the rules falling under it, so a compiled envelope carries
    /// every rule a touch inside the scope can resolve to.
    /// </remarks>
    /// <param name="rules">The project's rules, canonicalized.</param>
    /// <param name="canonicalRoot">The scope's root, in canonical form.</param>
    /// <returns>The rules that govern the scope. Never null.</returns>
    internal IReadOnlyList<PathRule> RulesInScope(IReadOnlyList<PathRule> rules, string canonicalRoot)
    {
        List<PathRule> governing = [];

        foreach (PathRule rule in rules)
        {
            bool coversRoot = ContainsPath(rule.Path, canonicalRoot, rule.IncludeSubfolders);
            bool fallsUnderRoot = ContainsPath(canonicalRoot, rule.Path, includeSubfolders: true);

            if (coversRoot || fallsUnderRoot)
                governing.Add(rule);
        }

        return governing;
    }

    /// <summary>Reports whether one canonical path contains another.</summary>
    /// <remarks>
    /// A path contains its own path, and contains what is under it when the rule includes subfolders.
    /// </remarks>
    /// <param name="basePath">The canonical path of the rule being tested.</param>
    /// <param name="targetPath">The canonical path being checked if it is in the rule path.</param>
    /// <param name="includeSubfolders">Whether the rule include subfolders.</param>
    /// <returns>True when the rule's path covers the target.</returns>
    internal static bool ContainsPath(string basePath, string targetPath, bool includeSubfolders)
    {
        if (string.Equals(basePath, targetPath, StringComparison.Ordinal))
            return true;

        if (!includeSubfolders)
            return false;

        if (targetPath.Length <= basePath.Length)
            return false;

        if (!targetPath.StartsWith(basePath, StringComparison.Ordinal))
            return false;

        // The rule's path must end at a segment boundary, so "/a/b" covers "/a/b/c" and never "/a/bc".
        char boundary = targetPath[basePath.Length];

        return boundary == Path.DirectorySeparatorChar || boundary == Path.AltDirectorySeparatorChar;
    }
}
