using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Spondere.Client.Policy;
using Spondere.Core.Content;
using Spondere.Core.Persistence;

namespace Spondere.Client.Hubs;

/// <summary>The hub the browser holds for policy: path rules, instance tool rules, and stream tool overrides.</summary>
/// <remarks>
/// Path rules write to the local policy folder through the path policy store. Instance tool rules write to the
/// server through the remote tool policy store. Stream tool overrides are recorded on the stream tape through
/// the policy provider.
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

    /// <summary>Reads an instance's tool rules from the server.</summary>
    public Task<IReadOnlyList<ToolRule>> GetInstanceToolRules(string instanceId)
        => _toolPolicyStore.ReadAsync(instanceId, Context.ConnectionAborted);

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
