using Spondere.Abstractions.Events;
using Spondere.Nodes.StreamOperations;

namespace Spondere.Nodes.ContextWindow.Helpers;

/// <summary>Attributes token costs to the window's items as the walk reports them.</summary>
/// <remarks>
/// Fed by the walk with the item lifecycle and the stream's InferenceCompleted reports.
/// A measured report settles the items that arrived since the previous measured report: the delta splits
/// across them in proportion to their chars/4 estimate. Items keep their estimates when the delta is zero
/// or negative. An anchored item that is removed or stripped has its subtracted cost added back into the
/// next delta, so stripping or dropping it does not corrupt the attribution to surviving items. An item
/// that arrived after the last report and left before it is measured leaves no trace.
/// The window's stated size anchors to the latest measured report; before the first measured report it is the
/// sum of the item estimates.
/// A report is measured when it carries no tags, or one of its tags is in the included set; every other report
/// is skipped. Tagged reports describe another pass over the window, not the window itself.
/// </remarks>
internal sealed class WindowMeasurement
{
    private readonly HashSet<string> _includedTags;
    private readonly Dictionary<int, long> _costs = [];
    private readonly List<int> _pending = [];
    private readonly HashSet<int> _unmeasured = [];
    private long _removedSinceReport;
    private long? _anchorInputTokens;

    /// <summary>Creates a measurement with the given included tags.</summary>
    /// <param name="includedTags">Tags whose reports are measured, alongside untagged reports. Empty when null.</param>
    public WindowMeasurement(IEnumerable<string>? includedTags = null)
    {
        _includedTags = includedTags is null ? [] : new HashSet<string>(includedTags, StringComparer.Ordinal);
    }

    /// <summary>Registers an added item at its chars/4 estimate.</summary>
    /// <remarks>Re-adding a removed seq replaces its cost and re-pends it for attribution.</remarks>
    public void AddItem(int seq, long estimatedCost)
    {
        _costs[seq] = estimatedCost;
        _unmeasured.Add(seq);
        if (!_pending.Contains(seq))
            _pending.Add(seq);
    }

    /// <summary>Removes an item and accumulates its cost toward the next report's delta.</summary>
    /// <remarks>
    /// Removing a seq that is not live is a no-op. An item that arrived after the last measured report (it is in
    /// the pending set) never contributed to any anchor, so its removal is not added back into the next delta;
    /// it just leaves the pending set. Only items that were part of the last anchor's window are added back.
    /// </remarks>
    public void RemoveItem(int seq)
    {
        if (!_costs.Remove(seq, out long cost))
            return;

        _unmeasured.Remove(seq);

        int pendingIndex = _pending.IndexOf(seq);
        if (pendingIndex >= 0)
        {
            _pending.RemoveAt(pendingIndex);
            return;
        }

        _removedSinceReport += cost;
    }

    /// <summary>Subtracts a stripped part's share of an item's cost.</summary>
    /// <remarks>
    /// The item stays live; only its attributed cost drops, clamped at zero. When the item predates the last
    /// measured report, the subtracted share is added back to the next report's delta; a pending item's strip
    /// only lowers its own pending cost.
    /// </remarks>
    public void SubtractPartCost(int seq, long removedCost)
    {
        if (!_costs.TryGetValue(seq, out long current))
            return;

        long applied = Math.Min(current, Math.Max(0, removedCost));
        _costs[seq] = current - applied;

        if (!_pending.Contains(seq))
            _removedSinceReport += applied;
    }

    /// <summary>Merges absorbed items into the kept item, summing costs and dropping the absorbed seqs.</summary>
    /// <remarks>
    /// Absorbed seqs leave the unmeasured and pending sets without touching the removed-since-report
    /// accumulator: their content is not gone, it moved into the kept item. The kept item stays pending when
    /// it or any absorbed item was pending, so a later measured report attributes the merged cost across the
    /// absorbed members' merged seq rather than dropping it. Note the trade-off: when the kept item had already
    /// settled but an absorbed member had not, the absorbed member's cost is folded into an already-settled
    /// entry and the kept item becomes pending again with the summed cost, so that portion is attributed again
    /// by the next report instead of being treated as settled.
    /// </remarks>
    /// <param name="keptSeq">The seq that survives the merge. Its pending/settled status is preserved, extended by any absorbed pending member.</param>
    /// <param name="absorbedSeqs">The seqs merged into <paramref name="keptSeq"/>. Seqs that are not live are ignored.</param>
    public void MergeItems(int keptSeq, IReadOnlyList<int> absorbedSeqs)
    {
        long total = _costs.TryGetValue(keptSeq, out long keptCost) ? keptCost : 0;
        bool pending = _pending.Contains(keptSeq);

        foreach (int seq in absorbedSeqs)
        {
            if (!_costs.Remove(seq, out long cost))
                continue;

            total += cost;
            _unmeasured.Remove(seq);
            if (_pending.Remove(seq))
                pending = true;
        }

        _costs[keptSeq] = total;
        if (pending && !_pending.Contains(keptSeq))
            _pending.Add(keptSeq);
    }

    /// <summary>Reads the cost attributed to a live item.</summary>
    /// <exception cref="KeyNotFoundException">The seq is not live.</exception>
    public long CostOf(int seq)
        => _costs[seq];

    /// <summary>Measures one InferenceCompleted report, or skips it when it is not a window report.</summary>
    /// <remarks>
    /// A report is measured when it carries no tags, or one of its tags is in the included set. Every other
    /// report is skipped. The delta (plus the costs of items removed since the previous measured report) splits
    /// across the pending items in proportion to their estimates, largest remainder first. The pending items
    /// keep their estimates when the effective delta is zero or negative, or when the first measured report
    /// arrives (no prior anchor to delta against).
    /// </remarks>
    public void MeasureInferenceCompleted(EventEnvelope envelope)
    {
        IReadOnlyList<string> tags = EventDataReader.ReadTags(envelope);
        if (tags.Count > 0 && !tags.Any(_includedTags.Contains))
            return;

        long? inputTokens = EventDataReader.ReadInputTokens(envelope);
        if (inputTokens is null)
            return;

        if (_anchorInputTokens is { } anchor)
        {
            long effective = inputTokens.Value - anchor + _removedSinceReport;
            if (effective > 0 && _pending.Count > 0)
                SplitDelta(effective);
        }

        _anchorInputTokens = inputTokens.Value;
        _removedSinceReport = 0;
        _pending.Clear();
    }

    /// <summary>Computes the window's token count. Never negative.</summary>
    /// <remarks>
    /// Anchored to the latest measured report: its input_tokens, minus the costs of the items removed since
    /// it, plus the pending items' costs. Before the first measured report, the sum of the item estimates.
    /// </remarks>
    public long ComputeTokenCount()
    {
        if (_anchorInputTokens is not { } anchor)
        {
            long sum = 0;
            foreach (long cost in _costs.Values)
                sum += cost;
            return sum;
        }

        long pending = 0;
        foreach (int seq in _pending)
            pending += _costs[seq];

        return Math.Max(0, anchor - _removedSinceReport + pending);
    }

    /// <summary>Sums the costs of the items no measured report has settled.</summary>
    /// <returns>The unmeasured portion of the window's token count, before anchoring.</returns>
    public long UnmeasuredCost()
    {
        long total = 0;
        foreach (int seq in _unmeasured)
            total += _costs[seq];
        return total;
    }

    /// <summary>Settles every live item and returns the final per-seq costs, clamped to int range.</summary>
    public IReadOnlyDictionary<int, int> SettleItemCosts()
    {
        Dictionary<int, int> settled = new(_costs.Count);
        foreach ((int seq, long cost) in _costs)
            settled[seq] = (int)Math.Min(Math.Max(cost, 0), int.MaxValue);
        return settled;
    }

    /// <summary>Splits a delta across the pending items in proportion to their estimates, largest remainder first.</summary>
    private void SplitDelta(long effectiveDelta)
    {
        long total = 0;
        foreach (int seq in _pending)
            total += _costs[seq];
        if (total <= 0)
            return;

        long[] floors = new long[_pending.Count];
        long[] remainders = new long[_pending.Count];
        long distributed = 0;
        for (int i = 0; i < _pending.Count; i++)
        {
            long remainderProduct = effectiveDelta * _costs[_pending[i]];
            floors[i] = remainderProduct / total;
            remainders[i] = remainderProduct - floors[i] * total;
            distributed += floors[i];
        }

        long left = effectiveDelta - distributed;
        int[] order = Enumerable.Range(0, _pending.Count)
            .OrderByDescending(i => remainders[i])
            .ThenBy(i => _pending[i])
            .ToArray();
        for (int k = 0; k < left; k++)
            floors[order[k]]++;

        for (int i = 0; i < _pending.Count; i++)
        {
            _costs[_pending[i]] = floors[i];
            _unmeasured.Remove(_pending[i]);
        }
    }
}
