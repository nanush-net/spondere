using Spondere.Client.Policy;
using Spondere.Core.Content;

namespace Spondere.Client.Gate;

/// <summary>Selects the access level an action requires, and reads the rule for it.</summary>
internal static class PathRuleMapper
{
    internal static PathAccessLevel ActionToAccessLevel(GatePathAction gatePathAction) => gatePathAction switch
    {
        GatePathAction.Read or GatePathAction.List or GatePathAction.Stat or GatePathAction.Exists => PathAccessLevel.Read,
        GatePathAction.Write or GatePathAction.Delete => PathAccessLevel.Write,
        _ => throw new ArgumentOutOfRangeException(
            nameof(gatePathAction),
            gatePathAction,
            "A dual-path action reaches no single-path check; the transfer members translate it first."),
    };

    internal static bool TryGetStrictestAccessLevel(IReadOnlyList<string> actions, out PathAccessLevel accessLevel)
    {
        accessLevel = PathAccessLevel.Read;

        foreach (string action in actions)
        {
            if (!TryParse(action, out GatePathAction parsed))
                return false;

            if (ActionToAccessLevel(parsed) == PathAccessLevel.Write)
                accessLevel = PathAccessLevel.Write;
        }

        return true;
    }

    internal static PolicyRuleType GetAccessLevelPolicyRule(PathRule rule, PathAccessLevel accessLevel)
        => accessLevel == PathAccessLevel.Read ? rule.ReadType : rule.WriteType;

    /// <summary>Collects every access level the declaration's path actions require.</summary>
    /// <param name="actions">The action names the declaration names, matched ignoring case.</param>
    /// <returns>Every access level at least one name requires; empty when a name is outside the vocabulary.</returns>
    internal static List<PathAccessLevel> GetRequiredAccessLevels(IReadOnlyList<string> actions)
    {
        List<PathAccessLevel> levels = [];

        foreach (string action in actions)
        {
            if (!TryParse(action, out GatePathAction parsed))
                return [];

            PathAccessLevel level = ActionToAccessLevel(parsed);

            if (!levels.Contains(level))
                levels.Add(level);
        }

        return levels;
    }

    /// <summary>Parses one single-path action name.</summary>
    /// <param name="action">The action name, matched ignoring case.</param>
    /// <param name="parsed">The parsed action, when the name is known.</param>
    /// <returns>True when the name is a single-path action; false when it is outside the vocabulary or dual-path.</returns>
    private static bool TryParse(string action, out GatePathAction parsed)
    {
        if (!Enum.TryParse(action, ignoreCase: true, out parsed) || !Enum.IsDefined(parsed))
            return false;

        return parsed is not (GatePathAction.Move or GatePathAction.Copy or GatePathAction.Archive);
    }
}
