using Spondere.Abstractions.Policy;
using Spondere.Abstractions.Tools;
using Spondere.Core.Content;
using Spondere.Core.Policy;

namespace Spondere.Client.Policy;

/// <summary>The policy provider: gathers every policy section the gate consumes, and records stream-level policy overrides.</summary>
/// <remarks>
/// Gathers; never decides, never merges. Storage location and gate-policy role are different axes:
/// filesystem rules are local, budget values come from the config chain, server deny patterns come from the
/// server, and zone paths come from the client data layout. The provider gathers all of them, so an evaluator
/// consumes a section without knowing where it lives.
/// <para>
/// One call per evaluation. The gate fetches the bundle once and hands each evaluator its section, so every
/// evaluator of one call sees the same policy state.
/// </para>
/// <para>
/// No cache. Every call reads through the underlying services; whatever caching those services own stays theirs.
/// An edit takes effect on the next evaluation.
/// </para>
/// </remarks>
public interface IPolicyProvider
{
    /// <summary>Gathers the policy bundle for one evaluation.</summary>
    /// <remarks>The caller resolves the user and the project; neither is supplied by the model.</remarks>
    /// <param name="userId">Id of the signed-in user, resolved from the login session.</param>
    /// <param name="projectId">Id of the project the call acts within, resolved from the stream's project reference.</param>
    /// <param name="streamId">Id of the stream the call belongs to, attached by the tool execution node.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The gathered sections. Never null; a section with no data is empty.</returns>
    Task<PolicyBundle> GetPolicyAsync(
        Guid userId,
        string projectId,
        string streamId,
        CancellationToken cancellationToken);

    /// <summary>Gathers the tool restrictions for a stream, narrowed by the stream's tape.</summary>
    /// <param name="streamId">Id of the stream whose instance holds the tool rules.</param>
    /// <param name="cancellationToken">Cancels the gather.</param>
    /// <exception cref="InvalidOperationException">The stream was not found, the stream has no instance reference, or the instance was not found.</exception>
    /// <returns>The stream's tool policy view. Never null.</returns>
    Task<StreamEffectiveToolsPolicy> GatherStreamEffectiveToolsPolicyAsync(
        string streamId,
        CancellationToken cancellationToken);

    /// <summary>Gathers the tool restrictions for an instance.</summary>
    /// <param name="instanceId">Id of the instance whose tool rules are read.</param>
    /// <param name="cancellationToken">Cancels the gather.</param>
    /// <exception cref="InvalidOperationException">The instance does not exist.</exception>
    /// <returns>The merged rules (every registered tool, plus any stored or provided tool this client cannot run), and the registry descriptors. Never null.</returns>
    Task<(IReadOnlyList<ToolRule> Rules, IReadOnlyList<ToolDescriptor> Descriptors)> GatherInstanceToolsPolicyAsync(
        string instanceId,
        CancellationToken cancellationToken);

    /// <summary>Records a tool policy override on the stream's tape.</summary>
    /// <remarks>
    /// The override narrows the instance's tool policy at the stream scope. A null restriction removes the
    /// stream's narrowing for the tool, reverting it to the instance base.
    /// </remarks>
    /// <param name="streamId">Id of the stream.</param>
    /// <param name="toolName">The tool the override applies to.</param>
    /// <param name="restriction">The restriction to apply, or null to remove the stream's narrowing for the tool.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    Task RecordToolPolicyOverrideAsync(
        string streamId,
        string toolName,
        PolicyRuleType? restriction,
        CancellationToken cancellationToken);
}
