using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Spondere.Abstractions.Policy;
using Spondere.Abstractions.Tools;
using Spondere.Client.Policy;
using Spondere.Core.Content;
using Spondere.Core.Persistence;
using Spondere.Core.Policy;

namespace Spondere.Client.Hubs;

/// <summary>The hub the browser holds for policy: path rules, instance tool rules, stream tool overrides, and instance dispatch grants.</summary>
/// <remarks>
/// Path rules read and write through the path policy store: <see cref="GetPathRules"/> reads a project's rules,
/// <see cref="WritePathRules"/> replaces them.
/// <see cref="GetInstanceToolPolicy"/> reads an instance's tool policy: every registered tool with its descriptor and current rule.
/// <see cref="WriteInstanceToolRules"/> writes an instance's tool rules.
/// <see cref="GetStreamToolPolicy"/> reads a stream's effective tool policy.
/// <see cref="WriteStreamToolPolicyOverride"/> records a stream tool override on the stream tape.
/// <see cref="GetInstanceDispatchPolicy"/> reads an instance's dispatch grants.
/// <see cref="WriteInstanceDispatchPolicy"/> replaces an instance's dispatch grants.
/// </remarks>
[Authorize]
public sealed class PolicyHub : Hub
{
    private readonly IPolicyStore<PathRule> _pathPolicyStore;
    private readonly IPolicyStore<ToolRule> _toolPolicyStore;
    private readonly IPolicyStore<DispatchRule> _dispatchPolicyStore;
    private readonly IPolicyProvider _policyProvider;
    private readonly NodeProvidedToolPolicy _nodeProvidedToolPolicy;

    public PolicyHub(
        IPolicyStore<PathRule> pathPolicyStore,
        IPolicyStore<ToolRule> toolPolicyStore,
        IPolicyStore<DispatchRule> dispatchPolicyStore,
        IPolicyProvider policyProvider,
        NodeProvidedToolPolicy nodeProvidedToolPolicy)
    {
        _pathPolicyStore = pathPolicyStore;
        _toolPolicyStore = toolPolicyStore;
        _dispatchPolicyStore = dispatchPolicyStore;
        _policyProvider = policyProvider;
        _nodeProvidedToolPolicy = nodeProvidedToolPolicy;
    }

    /// <summary>Reads a project's filesystem rules from the policy folder.</summary>
    public Task<IReadOnlyList<PathRule>> GetPathRules(string projectId)
        => _pathPolicyStore.ReadAsync(projectId, Context.ConnectionAborted);

    /// <summary>Replaces a project's filesystem rules as one atomic write.</summary>
    public Task WritePathRules(string projectId, IReadOnlyList<PathRule> rules)
        => _pathPolicyStore.WriteAsync(projectId, rules, Context.ConnectionAborted);

    /// <summary>Reads an instance's tool policy: every registered tool with its current rule and descriptor.</summary>
    /// <param name="instanceId">Id of the instance.</param>
    /// <exception cref="InvalidOperationException">The instance does not exist.</exception>
    /// <returns>One entry per registered tool. A tool with no saved rule carries Deny, except a provided tool: a locked provided tool carries its declared default rule, an overridable provided tool carries the stored rule or its declared default. <see cref="ToolPolicyDto.UserOverridable"/> is false for provided tools the user may not edit. Never null.</returns>
    public async Task<IReadOnlyList<ToolPolicyDto>> GetInstanceToolPolicy(string instanceId)
    {
        (IReadOnlyList<ToolRule> rules, IReadOnlyList<ToolDescriptor> descriptors) =
            await _policyProvider.GatherInstanceToolsPolicyAsync(instanceId, Context.ConnectionAborted);

        IReadOnlyList<NodeProvidedToolDeclaration> provided =
            await _nodeProvidedToolPolicy.GetProvidedToolsForInstanceAsync(instanceId, Context.ConnectionAborted);
        Dictionary<string, bool> userOverridable = provided
            .ToDictionary(p => p.ToolName, p => p.UserOverridable, StringComparer.Ordinal);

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
                    r.PolicyRule,
                    UserOverridable: userOverridable.GetValueOrDefault(r.ToolName, true));
            })
            .ToList();
    }

    /// <summary>Reads a stream's effective tool policy: every tool the instance allows, with its override and effective rule.</summary>
    /// <param name="streamId">Id of the stream.</param>
    /// <exception cref="InvalidOperationException">The stream was not found, the stream has no instance reference, or the instance was not found.</exception>
    /// <returns>One entry per tool the instance does not deny. Tools with no stream override carry null StreamOverride. <see cref="ToolPolicyDto.UserOverridable"/> is false for provided tools the user may not edit. Never null.</returns>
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
                    kvp.Value,
                    policy.UserOverridable.GetValueOrDefault(toolName, true));
            })
            .ToList();
    }

    /// <summary>Replaces an instance's tool rules as one atomic write.</summary>
    /// <exception cref="HubException">A rule for a tool the graph provides with overrides disabled differs from the tool's declared default rule.</exception>
    /// <exception cref="InvalidOperationException">The instance does not exist.</exception>
    public async Task WriteInstanceToolRules(string instanceId, IReadOnlyList<ToolRule> rules)
    {
        await RejectLockedRuleChangesAsync(instanceId, rules, Context.ConnectionAborted);
        await _toolPolicyStore.WriteAsync(instanceId, rules, Context.ConnectionAborted);
    }

    /// <summary>Rejects a rule write that would change a tool the graph provides with overrides disabled.</summary>
    /// <remarks>
    /// The config surface round-trips the full rule set on every save.
    /// An unchanged rule for a locked tool passes.
    /// A rule that differs from the tool's declared default is rejected.
    /// Locked tools resolve to their declared default, so that is the value the config surface displays and round-trips.
    /// </remarks>
    private async Task RejectLockedRuleChangesAsync(string instanceId, IReadOnlyList<ToolRule> rules, CancellationToken cancellationToken)
    {
        IReadOnlyList<NodeProvidedToolDeclaration> provided =
            await _nodeProvidedToolPolicy.GetProvidedToolsForInstanceAsync(instanceId, cancellationToken);
        Dictionary<string, PolicyRuleType> lockedDefaults = provided
            .Where(p => !p.UserOverridable)
            .ToDictionary(p => p.ToolName, p => p.DefaultRule, StringComparer.Ordinal);
        if (lockedDefaults.Count == 0)
            return;

        List<string> changed = rules
            .Where(rule => lockedDefaults.TryGetValue(rule.ToolName, out PolicyRuleType declared)
                && declared != rule.PolicyRule)
            .Select(rule => rule.ToolName)
            .ToList();

        if (changed.Count > 0)
            throw new HubException($"The graph provides these tools and they cannot be changed: {string.Join(", ", changed)}");
    }

    /// <summary>Records a tool policy override on the stream's tape.</summary>
    /// <remarks>
    /// An override for a tool the graph provides with overrides disabled has no effect on the effective policy.
    /// </remarks>
    /// <param name="streamId">Id of the stream.</param>
    /// <param name="toolName">The tool the override applies to.</param>
    /// <param name="restriction">The restriction to apply ("Allow", "Hitl", "Deny"), or null to remove the stream's narrowing for the tool.</param>
    /// <exception cref="ArgumentException"><paramref name="restriction"/> is not "Allow", "Hitl", or "Deny".</exception>
    public Task WriteStreamToolPolicyOverride(string streamId, string toolName, string? restriction)
        => _policyProvider.RecordToolPolicyOverrideAsync(
            streamId,
            toolName,
            restriction is null ? null : Enum.Parse<PolicyRuleType>(restriction),
            Context.ConnectionAborted);

    /// <summary>Reads an instance's dispatch grants: the targets the instance may dispatch to.</summary>
    /// <param name="instanceId">Id of the instance.</param>
    /// <returns>One grant per allowed target. Never null.</returns>
    public Task<IReadOnlyList<DispatchRule>> GetInstanceDispatchPolicy(string instanceId)
        => _dispatchPolicyStore.ReadAsync(instanceId, Context.ConnectionAborted);

    /// <summary>Replaces an instance's dispatch grants as one atomic write.</summary>
    public Task WriteInstanceDispatchPolicy(string instanceId, IReadOnlyList<DispatchRule> rules)
        => _dispatchPolicyStore.WriteAsync(instanceId, rules, Context.ConnectionAborted);
}
