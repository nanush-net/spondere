using Spondere.Abstractions.Policy;
using Spondere.Core.Content;
using Spondere.Core.Policy;

namespace Spondere.Client.Policy;

/// <summary>Every policy section the gate consumes, gathered for one evaluation.</summary>
/// <remarks>
/// The provider fills each section from the layer that holds it and merges nothing. Each section keeps its layer
/// identity, because the path evaluator's evaluation order is the merge algorithm. A section with no data is
/// empty, never null.
/// </remarks>
public sealed class PolicyBundle
{
    /// <summary>Creates a policy bundle.</summary>
    /// <param name="fsRules">The user's filesystem rules for the project.</param>
    /// <param name="budget">The resolved budget for the stream.</param>
    /// <param name="serverDenyPatterns">Server deny patterns that apply to this operating system.</param>
    /// <param name="protectedZones">The protected zone and policy folder paths.</param>
    /// <param name="hitlRules">The HITL requirements for the project.</param>
    /// <param name="approvals">The valid stream approvals.</param>
    /// <param name="tools">The restriction each restricted tool carries, keyed by tool name.</param>
    /// <param name="dispatch">The grants naming the instances the instance may dispatch to.</param>
    internal PolicyBundle(
        IReadOnlyList<PathRule> fsRules,
        BudgetPolicy budget,
        IReadOnlyList<string> serverDenyPatterns,
        PolicyZones protectedZones,
        IReadOnlyList<HitlRule> hitlRules,
        IReadOnlyList<ApprovalRecord> approvals,
        IReadOnlyDictionary<string, PolicyRuleType> tools,
        IReadOnlyList<DispatchRule> dispatch)
    {
        FsRules = fsRules;
        Budget = budget;
        ServerDenyPatterns = serverDenyPatterns;
        ProtectedZones = protectedZones;
        HitlRules = hitlRules;
        Approvals = approvals;
        Tools = tools;
        Dispatch = dispatch;
    }

    /// <summary>The user's filesystem rules for the project, verbatim from the policy file.</summary>
    /// <value>Empty when the project has no rules. Never null.</value>
    internal IReadOnlyList<PathRule> FsRules { get; }

    /// <summary>The resolved budget for the stream.</summary>
    internal BudgetPolicy Budget { get; }

    /// <summary>Server deny patterns that apply to this operating system.</summary>
    /// <value>Empty while the server holds no deny patterns. Never null.</value>
    internal IReadOnlyList<string> ServerDenyPatterns { get; }

    /// <summary>The protected zone and policy folder paths.</summary>
    internal PolicyZones ProtectedZones { get; }

    /// <summary>The HITL requirements for the project.</summary>
    /// <value>Empty when no rule requires approval. Never null.</value>
    internal IReadOnlyList<HitlRule> HitlRules { get; }

    /// <summary>The valid stream approvals.</summary>
    /// <value>Empty when no approval is valid. Never null.</value>
    internal IReadOnlyList<ApprovalRecord> Approvals { get; }

    /// <summary>The stream's effective tool policy, keyed by tool name.</summary>
    /// <remarks>An absent entry means the tool is denied. Never null.</remarks>
    internal IReadOnlyDictionary<string, PolicyRuleType> Tools { get; }

    /// <summary>The grants naming the instances the instance may dispatch to.</summary>
    /// <value>Empty when the instance holds none. Never null.</value>
    internal IReadOnlyList<DispatchRule> Dispatch { get; }
}
