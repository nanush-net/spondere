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
    private readonly Func<Guid?> _userIdProvider;

    public PolicyHub(
        IPolicyStore<PathRule> pathPolicyStore,
        IPolicyStore<ToolRule> toolPolicyStore,
        IPolicyProvider policyProvider,
        Func<Guid?> userIdProvider)
    {
        _pathPolicyStore = pathPolicyStore;
        _toolPolicyStore = toolPolicyStore;
        _policyProvider = policyProvider;
        _userIdProvider = userIdProvider;
    }

    /// <summary>Reads a project's filesystem rules from the policy folder.</summary>
    public Task<IReadOnlyList<PathRule>> GetPathRules(string projectId)
        => _pathPolicyStore.ReadAsync(RequireUserId(), projectId, Context.ConnectionAborted);

    /// <summary>Replaces a project's filesystem rules as one atomic write.</summary>
    public Task WritePathRules(string projectId, IReadOnlyList<PathRule> rules)
        => _pathPolicyStore.WriteAsync(RequireUserId(), projectId, rules, Context.ConnectionAborted);

    /// <summary>Reads an instance's tool rules from the server.</summary>
    public Task<IReadOnlyList<ToolRule>> GetInstanceToolRules(string instanceId)
        => _toolPolicyStore.ReadAsync(RequireUserId(), instanceId, Context.ConnectionAborted);

    /// <summary>Replaces an instance's tool rules as one atomic write.</summary>
    public Task WriteInstanceToolRules(string instanceId, IReadOnlyList<ToolRule> rules)
        => _toolPolicyStore.WriteAsync(RequireUserId(), instanceId, rules, Context.ConnectionAborted);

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

    /// <summary>Reads the signed-in user's id, which keys the policy stores.</summary>
    /// <returns>The user id. Never null.</returns>
    /// <exception cref="InvalidOperationException">No user is signed in.</exception>
    private Guid RequireUserId()
        => _userIdProvider()
            ?? throw new InvalidOperationException("A policy operation needs a signed-in user.");
}
