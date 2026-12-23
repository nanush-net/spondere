using System.Collections.Concurrent;

namespace Spondere.Server.Auth;

/// <summary>Throttles repeated failures per key.</summary>
/// <remarks>
/// The first few failures are free; after that each attempt has to wait out a backoff that doubles with every
/// further failure. A success clears the key's record.
/// <para>
/// The key is chosen by the caller: a source address for login, a user id for a password change. One key cannot
/// exhaust another's attempts. In local mode every request comes from the loopback address, which makes an
/// address-keyed throttle a global one - the same thing, because there is one source.
/// </para>
/// </remarks>
internal sealed class FailureThrottle
{
    private const int FailuresBeforeBackoff = 3;
    private static readonly TimeSpan FirstBackoff = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaximumBackoff = TimeSpan.FromMinutes(5);

    private readonly ConcurrentDictionary<string, SourceRecord> _records = new(StringComparer.Ordinal);

    /// <summary>Reports how long a key has to wait before its next attempt.</summary>
    /// <param name="key">The throttle key the attempt is checked against.</param>
    /// <returns>The remaining wait, or <see cref="TimeSpan.Zero"/> when the key may attempt now.</returns>
    internal TimeSpan RemainingBackoff(string key)
    {
        if (!_records.TryGetValue(key, out SourceRecord? record))
            return TimeSpan.Zero;

        lock (record)
        {
            if (record.Failures < FailuresBeforeBackoff || record.NextAttemptAt is null)
                return TimeSpan.Zero;

            TimeSpan remaining = record.NextAttemptAt.Value - DateTimeOffset.UtcNow;
            return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
        }
    }

    /// <summary>Records a failed attempt and moves the key's next attempt out.</summary>
    /// <param name="key">The throttle key the failure belongs to.</param>
    internal void RecordFailure(string key)
    {
        SourceRecord record = _records.GetOrAdd(key, _ => new SourceRecord());

        lock (record)
        {
            record.Failures++;

            if (record.Failures < FailuresBeforeBackoff)
                return;

            int doublings = record.Failures - FailuresBeforeBackoff;
            TimeSpan backoff = TimeSpan.FromTicks(FirstBackoff.Ticks * (1L << Math.Min(doublings, 16)));

            record.NextAttemptAt = DateTimeOffset.UtcNow
                + (backoff > MaximumBackoff ? MaximumBackoff : backoff);
        }
    }

    /// <summary>Clears a key's failures after a successful attempt.</summary>
    /// <param name="key">The throttle key to clear.</param>
    internal void RecordSuccess(string key)
        => _records.TryRemove(key, out _);

    /// <summary>One key's failure count and next permitted attempt.</summary>
    private sealed class SourceRecord
    {
        /// <summary>Failures since the last success.</summary>
        internal int Failures { get; set; }

        /// <summary>Earliest time the key may attempt again, or null while under the threshold.</summary>
        internal DateTimeOffset? NextAttemptAt { get; set; }
    }
}
