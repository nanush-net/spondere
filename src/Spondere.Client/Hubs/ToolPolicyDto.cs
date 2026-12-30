using Spondere.Abstractions.Policy;
using Spondere.Core.Content;
using Spondere.Core.Policy;

namespace Spondere.Client.Hubs;

/// <summary>One tool's policy as the browser renders it: descriptor fields plus the current rule.</summary>
/// <remarks>
/// The instance surface sets <see cref="InstancePolicyRule"/> only. The stream surface sets every field.
/// <see cref="StreamOverride"/> is null when the stream has no override for the tool.
/// <see cref="StreamEffective"/> is the strictest of the instance base and the stream override.
/// <see cref="UserOverridable"/> is false for tools the graph provides with overrides disabled.
/// <see cref="Available"/> is false when this client cannot run the tool; the rule still round-trips on save,
/// and the tool cannot be invoked here.
/// </remarks>
public sealed record ToolPolicyDto(
    string ToolName,
    string DisplayName,
    string Description,
    string Category,
    PolicyRuleType InstancePolicyRule,
    PolicyRuleType? StreamOverride = null,
    PolicyRuleType? StreamEffective = null,
    bool UserOverridable = true,
    bool Available = true);
