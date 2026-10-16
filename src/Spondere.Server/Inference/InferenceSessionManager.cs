using System.Collections.Concurrent;

namespace Spondere.Server.Inference;

/// <summary>Tracks the active inference requests and the buffer each one owns.</summary>
/// <remarks>
/// A session is keyed by the user id and request id joined by a slash, and holds one content stream.
/// Session lifetime is owned here: once inference completes, a grace-period timer removes the session, and the
/// grace period covers client reconnect retries. Subscribers never remove a session; they are passive
/// consumers.
/// </remarks>
internal sealed class InferenceSessionManager
{
    private static readonly TimeSpan GracePeriod = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<string, ServerContentStream> _sessions = new();
    private readonly ConcurrentDictionary<string, Timer> _cleanupTimers = new();

    /// <summary>Gets the session for a key, adding one when it does not exist.</summary>
    /// <param name="sessionKey">Session key: user id and request id joined by a slash.</param>
    /// <param name="stream">The stream to add when the key is absent.</param>
    /// <returns>The session's stream, whether it already existed or was added. Never null.</returns>
    internal ServerContentStream GetOrAdd(string sessionKey, ServerContentStream stream)
    {
        return _sessions.GetOrAdd(sessionKey, stream);
    }

    /// <summary>Gets the session for a key.</summary>
    /// <param name="sessionKey">Session key: user id and request id joined by a slash.</param>
    /// <returns>The session's stream, or null when the key is absent.</returns>
    internal ServerContentStream? Get(string sessionKey)
    {
        return _sessions.TryGetValue(sessionKey, out ServerContentStream? stream) ? stream : null;
    }

    /// <summary>Schedules a session's removal after the grace period.</summary>
    /// <remarks>
    /// Called once inference completes. A reconnect arriving inside the window reads the buffer; once the timer
    /// fires, the session is removed.
    /// </remarks>
    /// <param name="sessionKey">Session key: user id and request id joined by a slash.</param>
    internal void ScheduleCleanup(string sessionKey)
    {
        Timer timer = new(_ => RemoveInternal(sessionKey), null, GracePeriod, Timeout.InfiniteTimeSpan);
        _cleanupTimers[sessionKey] = timer;
    }

    private void RemoveInternal(string sessionKey)
    {
        _sessions.TryRemove(sessionKey, out _);

        if (_cleanupTimers.TryRemove(sessionKey, out Timer? timer))
            timer.Dispose();
    }
}
