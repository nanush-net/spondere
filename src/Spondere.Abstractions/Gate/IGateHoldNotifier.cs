namespace Spondere.Abstractions.Gate;

/// <summary>The hold notifier the gate starts when an evaluation holds.</summary>
/// <remarks>
/// The gate parks the evaluation and calls this notifier to surface the hold to the user.
/// The notifier only starts the notification and remembers the hold until it is cleared; the gate waits for
/// the resolution through its own hold mechanism. Alpha ships one implementation: a browser modal over SignalR.
/// Headless hard-deny and external channels are future implementations of the same seam.
/// </remarks>
public interface IGateHoldNotifier
{
    /// <summary>Starts the hold notification for one held request.</summary>
    /// <param name="payload">The held request details, ready for the UI to render.</param>
    /// <param name="cancellationToken">Cancels the notification; a canceled hold is denied, never auto-approved.</param>
    /// <returns>A task that completes when the notification is sent.</returns>
    Task StartHoldAsync(GateHoldPayload payload, CancellationToken cancellationToken);

    /// <summary>Returns the holds currently waiting for a resolution for a stream.</summary>
    /// <remarks>
    /// Used to re-push the pending holds to a browser that connected after they were raised, so a reload does not
    /// lose the modal. The snapshot is a copy; the caller does not mutate it.
    /// </remarks>
    /// <param name="streamId">Id of the stream to list the pending holds for, or null for every pending hold.</param>
    /// <returns>The pending holds, one per held request. Never null.</returns>
    IReadOnlyList<GateHoldPayload> GetPendingHolds(string? streamId);

    /// <summary>Clears a hold, so it is no longer reported as pending.</summary>
    /// <remarks>
    /// Called after a resolution is accepted, so the pending list never reports a hold nobody is waiting on.
    /// Clearing an unknown request is a no-op.
    /// </remarks>
    /// <param name="requestId">Id of the held request.</param>
    void ClearHold(Guid requestId);
}
