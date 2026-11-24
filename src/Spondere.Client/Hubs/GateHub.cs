using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Spondere.Abstractions.Gate;

namespace Spondere.Client.Hubs;

/// <summary>The hub the browser holds for gate hold notifications and resolutions.</summary>
/// <remarks>
/// The gate pushes hold notifications to every connected browser through the hold notifier. The browser reacts
/// based on the active view: the stream viewport shows the modal, the roster or status bar updates its pill.
/// This hub handles the return path: the user's resolution. The hub takes plain delegates so SignalR can construct
/// it without knowing the gate's internals; the delegates are registered at the composition root. The hub stamps
/// the approver identity from the authenticated session; the browser never asserts identity.
/// </remarks>
[Authorize]
public sealed class GateHub : Hub
{
    private readonly Func<GateHoldResolution, CancellationToken, Task<bool>> _resolveHold;
    private readonly Func<Guid?> _getUserId;
    private readonly Func<string?, IReadOnlyList<GateHoldPayload>> _getPendingHolds;
    private readonly Action<Guid> _clearHold;

    /// <summary>Creates the hub. The delegates are the composition root's wiring to the gate and the notifier.</summary>
    /// <param name="resolveHold">Delivers a resolution to the parked evaluation; true when it was accepted.</param>
    /// <param name="getUserId">Id of the signed-in user, or null when no user is signed in.</param>
    /// <param name="getPendingHolds">The holds still waiting for a resolution, filtered by stream, or all of them.</param>
    /// <param name="clearHold">Drops a hold from the pending list once its resolution was accepted.</param>
    public GateHub(
        Func<GateHoldResolution, CancellationToken, Task<bool>> resolveHold,
        Func<Guid?> getUserId,
        Func<string?, IReadOnlyList<GateHoldPayload>> getPendingHolds,
        Action<Guid> clearHold)
    {
        _resolveHold = resolveHold;
        _getUserId = getUserId;
        _getPendingHolds = getPendingHolds;
        _clearHold = clearHold;
    }

    /// <summary>Re-pushes the holds still waiting for a resolution to the connecting browser.</summary>
    /// <remarks>
    /// A hold raised before this browser connected was pushed to the browsers that were connected then. Without
    /// this, a reload or a late-opening tab would never see it. Only the caller receives the replay.
    /// </remarks>
    public override async Task OnConnectedAsync()
    {
        foreach (GateHoldPayload hold in _getPendingHolds(null))
            await Clients.Caller.SendAsync("GateHold", hold);

        await base.OnConnectedAsync();
    }

    /// <summary>Delivers the user resolution for a held request.</summary>
    /// <remarks>
    /// The hub stamps the approver identity from the authenticated session. The browser sends the
    /// request id, the decision, and an optional grant and message. The gate accepts the first resolution
    /// per request; a duplicate or stale resolution returns false.
    /// </remarks>
    /// <param name="requestId">Id of the held request.</param>
    /// <param name="decision">The user decision: "approve", "approve_stream", "deny", or "end_run".</param>
    /// <param name="grant">Budget units granted, or null when the decision carries no grant.</param>
    /// <param name="message">The user note, or null.</param>
    /// <returns>True when the gate accepted the resolution; false when no hold waits or one already resolved.</returns>
    public async Task<bool> ResolveGate(Guid requestId, string decision, int? grant, string? message)
    {
        if (!TryParseDecision(decision, out GateHoldDecision parsed))
            return false;

        var resolution = new GateHoldResolution(requestId, parsed, _getUserId(), grant, message);

        bool accepted = await _resolveHold(resolution, Context.ConnectionAborted);

        if (accepted)
        {
            _clearHold(requestId);

            // Notify every browser so a hold resolved in one tab clears in all others.
            await Clients.All.SendAsync("GateHoldResolved", requestId, cancellationToken: Context.ConnectionAborted);
        }

        return accepted;
    }

    private static bool TryParseDecision(string decision, out GateHoldDecision parsed)
    {
        switch (decision.ToLowerInvariant())
        {
            case "approve":
                parsed = GateHoldDecision.Approve;
                return true;
            case "approve_stream":
                parsed = GateHoldDecision.ApproveStream;
                return true;
            case "deny":
                parsed = GateHoldDecision.Deny;
                return true;
            case "end_run":
                parsed = GateHoldDecision.EndRun;
                return true;
            default:
                parsed = default;
                return false;
        }
    }
}
