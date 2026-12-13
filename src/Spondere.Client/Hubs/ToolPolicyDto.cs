using Spondere.Abstractions.Policy;
using Spondere.Core.Content;
using Spondere.Core.Policy;

namespace Spondere.Client.Hubs;

/// <summary>One tool's policy as the browser renders it: descriptor fields plus the current rule.</summary>
/// <remarks>
/// The instance surface sets InstancePolicyRule only. The stream surface sets all fields:
/// StreamOverride is null when the stream has no override for the tool. StreamEffective is the strictest of the instance base and the stream override.
/// UserOverridable is false for tools provided by a node in the instance's archetype graph whose declaration opts out of editing; the config surface hides those rows.
/// </remarks>
public sealed record ToolPolicyDto(
    string ToolName,
    string DisplayName,
    string Description,
    string Category,
    PolicyRuleType InstancePolicyRule,
    PolicyRuleType? StreamOverride = null,
    PolicyRuleType? StreamEffective = null,
    bool UserOverridable = true);
