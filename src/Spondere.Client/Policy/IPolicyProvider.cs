namespace Spondere.Client.Policy;

/// <summary>The uniform read surface for every policy section the gate consumes.</summary>
/// <remarks>
/// Gathers; never decides, never merges, never writes. Storage location and gate-policy role are different axes:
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
internal interface IPolicyProvider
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
}
