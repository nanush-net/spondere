using Spondere.Abstractions.Types;
using Spondere.Core.Config;

namespace Spondere.Config;

/// <summary>Resolves a graph's config-surfaced inputs to the values a run uses.</summary>
/// <remarks>
/// A free-form input resolves through the profile value first, then the graph default. A pool input resolves
/// by validating the profile reference against its pool.
/// The node's own default is not part of the chain: it is the node's internal fallback.
/// </remarks>
public interface IConfigResolver
{
    /// <summary>Resolves every config-surfaced input of a graph.</summary>
    /// <param name="surface">The graph's config surface.</param>
    /// <param name="profile">The profile holding the authored values.</param>
    /// <param name="poolContext">The pool entries to validate against, or null when the graph has no pool input.</param>
    /// <param name="cancellationToken">Cancels the resolution.</param>
    /// <returns>The resolved config and every issue raised. Never null.</returns>
    Task<ResolutionResult> ResolveAsync(
        ConfigSurface surface,
        Profile profile,
        PoolContext? poolContext,
        CancellationToken cancellationToken);
}
