using Spondere.Abstractions.Policy;
using Spondere.Client.Policy;
using Spondere.Core.Content;
using Spondere.Core.Policy;

namespace Spondere.Client.Gate;

/// <summary>Selects the access level a declared action name carries, and reads the rule for it.</summary>
internal static class PathRuleMapper
{
    /// <summary>Try parsing an action into a read/write enum</summary>
    /// <param name="action">The action name the declaration states, matched ignoring case.</param>
    /// <param name="accessLevel">The access level the name carries, when the name is known.</param>
    /// <returns>True when the action is an access level: Read/Write.</returns>
    internal static bool TryParseAccessLevel(string action, out PathAccessLevel accessLevel)
        => Enum.TryParse(action, ignoreCase: true, out accessLevel) && Enum.IsDefined(accessLevel);

    /// <summary>Reads the policy cell that governs one access level of a rule.</summary>
    /// <param name="rule">The rule that covers the touched path.</param>
    /// <param name="accessLevel">The access level the touch carries.</param>
    /// <returns>The cell the touch answers to. Never null.</returns>
    internal static PolicyRuleType GetAccessLevelPolicyRule(PathRule rule, PathAccessLevel accessLevel)
        => accessLevel == PathAccessLevel.Read ? rule.ReadType : rule.WriteType;
}
