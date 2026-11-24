namespace Spondere.Abstractions.Gate;

/// <summary>Receives a hold's resolution from wherever the user answered.</summary>
/// <remarks>
/// The seam for delivering a user's decision back to the parked evaluation. The browser is one
/// implementation; an external channel (webhook, bot, email) can deliver through the same seam.
/// Resolutions are idempotent per request: the first one wins.
/// </remarks>
public interface IGateHoldResolver
{
    /// <summary>Delivers a hold's resolution back to the parked evaluation.</summary>
    /// <param name="resolution">The user's resolution, bound to its request by id.</param>
    /// <param name="cancellationToken">Cancels the delivery.</param>
    /// <returns>True when the resolution was accepted; false when no hold waits for it or one already resolved.</returns>
    Task<bool> ResolveHoldAsync(GateHoldResolution resolution, CancellationToken cancellationToken);
}
