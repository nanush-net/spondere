using Spondere.Core.Config;

namespace Spondere.Config;

/// <summary>Resolves a graph's config-surfaced inputs to the values a run uses.</summary>
/// <remarks>
/// An embedded input resolves through the profile value first, then the graph value, then the node default. A
/// pool input resolves by validating the profile reference against its pool entries.
/// A fixed input resolves from its graph value alone, so the profile cannot displace the author's pin.
/// </remarks>
public interface IConfigResolver
{
    /// <summary>Resolves every config-surfaced input of a graph.</summary>
    /// <param name="surface">The graph's config surface.</param>
    /// <param name="profile">The profile holding the authored values.</param>
    /// <param name="cancellationToken">Cancels the resolution.</param>
    /// <returns>The resolved config and every issue raised. Never null.</returns>
    Task<ResolutionResult> ResolveAsync(
        ConfigSurface surface,
        Profile profile,
        CancellationToken cancellationToken);
}