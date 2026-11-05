namespace Spondere.Client.Gate;

/// <summary>The user's answer to a hold, bound to its request.</summary>
/// <remarks>
/// The client process stamps <see cref="ApprovedBy"/> from the authenticated session; the browser never asserts
/// identity. In alpha the stamp is the proof of approval; a signed payload for external identity providers lands
/// in the same field later. Resolutions are idempotent per request: the first one wins.
/// </remarks>
internal sealed class GateHoldResolution
{
    /// <summary>Creates a resolution for one held request.</summary>
    /// <param name="requestId">Id of the held request; binds the resolution to it.</param>
    /// <param name="decision">The user's decision.</param>
    /// <param name="approvedBy">Id of the signed-in user who decided, or null when the resolution carries no identity.</param>
    /// <param name="grant">Budget units granted on a consume hold's approve, or null; budget mechanics settle the shape.</param>
    /// <param name="message">The user's note alongside the decision, or null.</param>
    internal GateHoldResolution(
        Guid requestId,
        GateHoldDecision decision,
        Guid? approvedBy,
        int? grant,
        string? message)
    {
        RequestId = requestId;
        Decision = decision;
        ApprovedBy = approvedBy;
        Grant = grant;
        Message = message;
        Timestamp = DateTimeOffset.UtcNow;
    }

    /// <summary>Id of the held request; binds the resolution to it.</summary>
    internal Guid RequestId { get; }

    /// <summary>The user's decision.</summary>
    internal GateHoldDecision Decision { get; }

    /// <summary>Id of the signed-in user who decided, or null when the resolution carries no identity.</summary>
    internal Guid? ApprovedBy { get; }

    /// <summary>Budget units granted on a consume hold's approve, or null.</summary>
    internal int? Grant { get; }

    /// <summary>The user's note alongside the decision, or null.</summary>
    internal string? Message { get; }

    /// <summary>When the client process stamped the resolution.</summary>
    internal DateTimeOffset Timestamp { get; }
}
