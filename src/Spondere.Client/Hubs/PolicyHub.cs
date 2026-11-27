using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Spondere.Abstractions.Tools;
using Spondere.Client.Policy;
using Spondere.Core.Content;
using Spondere.Core.Persistence;
using Spondere.Core.Policy;

namespace Spondere.Client.Hubs;

/// <summary>The hub the browser holds for policy: path rules, instance tool rules, and stream tool overrides.</summary>
/// <remarks>
/// Path rules read and write through the path policy store: <see cref="GetPathRules"/> reads a project's rules,
/// <see cref="WritePathRules"/> replaces them.
/// <see cref="GetInstanceToolPolicy"/> reads an instance's tool policy: every registered tool with its descriptor and current rule.
/// <see cref="WriteInstanceToolRules"/> writes an instance's tool rules.
/// <see cref="GetStreamToolPolicy"/> reads a stream's effective tool policy.
/// <see cref="WriteStreamToolPolicyOverride"/> records a stream tool override on the stream tape.
/// </remarks>
[Authorize]
public sealed class PolicyHub : Hub
{
    private readonly IPolicyStore<PathRule> _pathPolicyStore;
    private readonly IPolicyStore<ToolRule> _toolPolicyStore;
    private readonly IPolicyProvider _policyProvider;

    public PolicyHub(
        IPolicyStore<PathRule> pathPolicyStore,
        IPolicyStore<ToolRule> toolPolicyStore,
        IPolicyProvider policyProvider)
    {
        _pathPolicyStore = pathPolicyStore;
        _toolPolicyStore = toolPolicyStore;
        _policyProvider = policyProvider;
    }

    /// <summary>Reads a project's filesystem rules from the policy folder.</summary>
    public Task<IReadOnlyList<PathRule>> GetPathRules(string projectId)
        => _pathPolicyStore.ReadAsync(projectId, Context.ConnectionAborted);

    /// <summary>Replaces a project's filesystem rules as one atomic write.</summary>
    public Task WritePathRules(string projectId, IReadOnlyList<PathRule> rules)
        => _pathPolicyStore.WriteAsync(projectId, rules, Context.ConnectionAborted);

    /// <summary>Reads an instance's tool policy: every registered tool with its current rule and descriptor.</summary>
    /// <param name="instanceId">Id of the instance.</param>
    /// <returns>One entry per registered tool. Tools with no saved rule carry Deny. Never null.</returns>
    public async Task<IReadOnlyList<ToolPolicyDto>> GetInstanceToolPolicy(string instanceId)
    {
        (IReadOnlyList<ToolRule> rules, IReadOnlyList<ToolDescriptor> descriptors) =
            await _policyProvider.GatherInstanceToolsPolicyAsync(instanceId, Context.ConnectionAborted);

        Dictionary<string, ToolDescriptor> byName = descriptors.ToDictionary(d => d.ToolName, StringComparer.Ordinal);

        return rules
            .Select(r =>
            {
                ToolDescriptor? d = byName.GetValueOrDefault(r.ToolName);
                return new ToolPolicyDto(
                    r.ToolName,
                    d?.DisplayName ?? r.ToolName,
                    d?.Description ?? string.Empty,
                    d?.Category ?? "Uncategorized",
                    r.PolicyRule);
            })
            .ToList();
    }

    /// <summary>Reads a stream's effective tool policy: every tool the instance allows, with its override and effective rule.</summary>
    /// <param name="streamId">Id of the stream.</param>
    /// <returns>One entry per tool the instance does not deny. Tools with no stream override carry null StreamOverride. Never null.</returns>
    public async Task<IReadOnlyList<ToolPolicyDto>> GetStreamToolPolicy(string streamId)
    {
        StreamEffectiveToolsPolicy policy = await _policyProvider.GatherStreamEffectiveToolsPolicyAsync(streamId, Context.ConnectionAborted);
        Dictionary<string, ToolDescriptor> byName = policy.Descriptors.ToDictionary(d => d.ToolName, StringComparer.Ordinal);

        return policy.Effective
            .Select(kvp =>
            {
                string toolName = kvp.Key;
                ToolDescriptor? d = byName.GetValueOrDefault(toolName);
                PolicyRuleType? streamOverride = policy.StreamOverrides.GetValueOrDefault(toolName);
                return new ToolPolicyDto(
                    toolName,
                    d?.DisplayName ?? toolName,
                    d?.Description ?? string.Empty,
                    d?.Category ?? "Uncategorized",
                    policy.InstanceBase.GetValueOrDefault(toolName, PolicyRuleType.Deny),
                    streamOverride,
                    kvp.Value);
            })
            .ToList();
    }

    /// <summary>Replaces an instance's tool rules as one atomic write.</summary>
    public Task WriteInstanceToolRules(string instanceId, IReadOnlyList<ToolRule> rules)
        => _toolPolicyStore.WriteAsync(instanceId, rules, Context.ConnectionAborted);

    /// <summary>Records a tool policy override on the stream's tape.</summary>
    /// <param name="streamId">Id of the stream.</param>
    /// <param name="toolName">The tool the override applies to.</param>
    /// <param name="restriction">The restriction to apply ("Allow", "Hitl", "Deny"), or null to remove the stream's narrowing for the tool.</param>
    public Task WriteStreamToolPolicyOverride(string streamId, string toolName, string? restriction)
        => _policyProvider.RecordToolPolicyOverrideAsync(
            streamId,
            toolName,
            restriction is null ? null : Enum.Parse<PolicyRuleType>(restriction),
            Context.ConnectionAborted);
}
