using System.Collections.Concurrent;

namespace Spondere.Server.Inference;

// Tracks active inference requests by session key ({tenantId}/{requestId}).
// Each session holds a ServerContentStream (the shared buffer). Session
// lifecycle is owned here: after inference completes, a grace-period timer
// removes the session. Subscribers never call Remove - they are passive
// consumers. The grace period (30s) covers client reconnect retries.
internal sealed class InferenceSessionManager
{
    private static readonly TimeSpan GracePeriod = TimeSpan.FromSeconds(30);

    private readonly ConcurrentDictionary<string, ServerContentStream> _sessions = new();
    private readonly ConcurrentDictionary<string, Timer> _cleanupTimers = new();

    internal ServerContentStream GetOrAdd(string sessionKey, ServerContentStream stream)
    {
        return _sessions.GetOrAdd(sessionKey, stream);
    }

    internal ServerContentStream? Get(string sessionKey)
    {
        return _sessions.TryGetValue(sessionKey, out ServerContentStream? stream) ? stream : null;
    }

    // Schedule session removal after grace period. Called when inference
    // completes (MarkCompleted). If a GET reconnect arrives within the
    // window, the subscriber reads the buffer. After the timer fires,
    // the session is removed.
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