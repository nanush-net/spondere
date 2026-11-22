using Spondere.Core.Content;

namespace Spondere.Client.Hubs;

/// <summary>One tool's policy as the browser renders it: descriptor fields plus the current rule.</summary>
public sealed record InstanceToolPolicyDto(
    string ToolName,
    string DisplayName,
    string Description,
    PolicyRuleType PolicyRule);
