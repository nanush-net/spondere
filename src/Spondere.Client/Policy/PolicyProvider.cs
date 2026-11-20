using Spondere.Client.Configuration;
using Spondere.Client.Services.Config;
using Spondere.Core.Content;

namespace Spondere.Client.Policy;

/// <summary>Gathers every policy section the gate consumes from the layer that holds it.</summary>
/// <remarks>
/// Reads filesystem rules through the policy store, budget values through the config service, and zone
/// paths from the client data layout. Merges nothing: each section keeps its layer identity. Writes nothing: the
/// policy store remains the only write path.
/// <para>
/// Every call gathers fresh through the underlying services. The provider owns no cache, so an edit takes effect
/// on the next evaluation.
/// </para>
/// <para>
/// An empty section is policy: no authored requirement means no hold, and no assignment row means allowed. The
/// HITL, approval, and tool assignment sections stay empty until the layers that hold their rows have a reader.
/// </para>
/// </remarks>
internal sealed class PolicyProvider : IPolicyProvider
{
    private readonly FilePathPolicyStore _filePathPolicyStore;
    private readonly ConfigService _configService;
    private readonly ClientDataLayout _dataLayout;

    /// <summary>Creates the provider over the services that own each section.</summary>
    /// <param name="filePathPolicyStore">The policy store that owns filesystem rules.</param>
    /// <param name="configService">The config service that resolves a stream's profile.</param>
    /// <param name="dataLayout">The client data layout that owns the zone paths.</param>
    internal PolicyProvider(
        FilePathPolicyStore filePathPolicyStore,
        ConfigService configService,
        ClientDataLayout dataLayout)
    {
        _filePathPolicyStore = filePathPolicyStore;
        _configService = configService;
        _dataLayout = dataLayout;
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The stream or its instance does not resolve, or the stream's budget value is malformed.</exception>
    public async Task<PolicyBundle> GetPolicyAsync(
        Guid userId,
        string projectId,
        string streamId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<PathRule> fsRules = await _filePathPolicyStore.ReadRulesAsync(
            userId, projectId, cancellationToken);

        BudgetPolicy budget = await _configService.ResolveStreamBudgetAsync(streamId, cancellationToken);
        PolicyZones zones = new(_dataLayout.SecretsRoot, _dataLayout.SafetyConfigRoot, _dataLayout.PolicyRoot);
        IReadOnlyList<HitlRule> hitlRules = await GatherHitlRulesAsync();
        IReadOnlyList<ApprovalRecord> approvals = await GatherApprovalsAsync();
        IReadOnlyDictionary<string, ToolRestriction> toolRestrictions = await GatherToolRestrictionsAsync();
        IReadOnlyList<string> serverDenyPatterns = []; // the server holds no deny patterns in alpha

        return new PolicyBundle(
            fsRules, budget, serverDenyPatterns, zones, hitlRules, approvals, toolRestrictions);
    }

    /// <summary>Gathers the HITL requirements that apply to the project.</summary>
    /// <returns>The requirements. Empty until the requirement rows have a producer. Never null.</returns>
    private static Task<IReadOnlyList<HitlRule>> GatherHitlRulesAsync()
    {
        // placeholder: HITL requirement rows, read from the project entity data
        return Task.FromResult<IReadOnlyList<HitlRule>>([]);
    }

    /// <summary>Gathers the approvals that are valid for the stream.</summary>
    /// <returns>The approvals. Empty until the approval store has a producer. Never null.</returns>
    private static Task<IReadOnlyList<ApprovalRecord>> GatherApprovalsAsync()
    {
        // placeholder: stream approvals, read from the server's approval store
        return Task.FromResult<IReadOnlyList<ApprovalRecord>>([]);
    }

    /// <summary>Gathers the restriction each restricted tool carries.</summary>
    /// <returns>One entry per restricted tool. Empty until the restriction rows have a producer. Never null.</returns>
    private static Task<IReadOnlyDictionary<string, ToolRestriction>> GatherToolRestrictionsAsync()
    {
        // placeholder: tool restriction rows, read from the project entity data
        return Task.FromResult<IReadOnlyDictionary<string, ToolRestriction>>(
            new Dictionary<string, ToolRestriction>());
    }
}
