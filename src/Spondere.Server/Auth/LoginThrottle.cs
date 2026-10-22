using System.Collections.Concurrent;

namespace Spondere.Server.Auth;

/// <summary>Throttles repeated login failures per source address.</summary>
/// <remarks>
/// The first few failures are free; after that each attempt has to wait out a backoff that doubles with every
/// further failure. A successful login clears the source's record.
/// <para>
/// The record is keyed by source address, so one source cannot exhaust another's attempts. In local mode every
/// request comes from the loopback address, which makes the throttle a global one - the same thing, because there
/// is one source.
/// </para>
/// </remarks>
internal sealed class LoginThrottle
{
    private const int FailuresBeforeBackoff = 3;
    private static readonly TimeSpan FirstBackoff = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaximumBackoff = TimeSpan.FromMinutes(5);

    private readonly ConcurrentDictionary<string, SourceRecord> _records = new(StringComparer.Ordinal);

    /// <summary>Reports how long a source has to wait before its next attempt.</summary>
    /// <param name="sourceAddress">The address the attempt came from.</param>
    /// <returns>The remaining wait, or <see cref="TimeSpan.Zero"/> when the source may attempt now.</returns>
    internal TimeSpan RemainingBackoff(string sourceAddress)
    {
        if (!_records.TryGetValue(sourceAddress, out SourceRecord? record))
            return TimeSpan.Zero;

        lock (record)
        {
            if (record.Failures < FailuresBeforeBackoff || record.NextAttemptAt is null)
                return TimeSpan.Zero;

            TimeSpan remaining = record.NextAttemptAt.Value - DateTimeOffset.UtcNow;
            return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
        }
    }

    /// <summary>Records a failed attempt and moves the source's next attempt out.</summary>
    /// <param name="sourceAddress">The address the attempt came from.</param>
    internal void RecordFailure(string sourceAddress)
    {
        SourceRecord record = _records.GetOrAdd(sourceAddress, _ => new SourceRecord());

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

    /// <summary>Clears a source's failures after a successful attempt.</summary>
    /// <param name="sourceAddress">The address the attempt came from.</param>
    internal void RecordSuccess(string sourceAddress)
        => _records.TryRemove(sourceAddress, out _);

    /// <summary>One source's failure count and next permitted attempt.</summary>
    private sealed class SourceRecord
    {
        /// <summary>Failures since the last success.</summary>
        internal int Failures { get; set; }

        /// <summary>Earliest time the source may attempt again, or null while under the threshold.</summary>
        internal DateTimeOffset? NextAttemptAt { get; set; }
    }
}
