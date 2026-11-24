using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Gate;
using Spondere.Client.Hubs;

namespace Spondere.Client.Gate;

/// <summary>The alpha hold notifier: surfaces holds to every connected browser over SignalR.</summary>
/// <remarks>
/// Pushes a hold notification to every connected browser. The gate parks the evaluation and waits;
/// this notifier only starts the notification. Each browser reacts based on the active view: the stream
/// viewport shows the modal, the roster or status bar updates its pill.
/// <para>
/// The pending list is the in-memory record of holds nobody has resolved yet. The hub reads it to
/// re-push the holds to a browser that connects late, and clears an entry through
/// <see cref="ClearHold"/> when a resolution is accepted. The gate clears through the same call when
/// the evaluation ends, however it ends.
/// </para>
/// </remarks>
internal sealed class GateHoldNotifier : IGateHoldNotifier
{
    private readonly IHubContext<GateHub> _hubContext;
    private readonly ILogger<GateHoldNotifier> _logger;
    private readonly ConcurrentDictionary<Guid, GateHoldPayload> _pending = new();

    public GateHoldNotifier(IHubContext<GateHub> hubContext, ILogger<GateHoldNotifier> logger)
    {
        _hubContext = hubContext;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task StartHoldAsync(GateHoldPayload payload, CancellationToken cancellationToken)
    {
        _pending[payload.RequestId] = payload;

        await _hubContext.Clients
            .All
            .SendAsync("GateHold", payload, cancellationToken);

        _logger.LogDebug("Pushed gate hold {RequestId} for stream {StreamId}", payload.RequestId, payload.StreamId);
    }

    /// <inheritdoc/>
    public void ClearHold(Guid requestId) => _pending.TryRemove(requestId, out _);

    /// <inheritdoc/>
    public IReadOnlyList<GateHoldPayload> GetPendingHolds(string? streamId) =>
        (streamId is null
            ? _pending.Values
            : _pending.Values.Where(hold => hold.StreamId == streamId))
        .ToList();
}
