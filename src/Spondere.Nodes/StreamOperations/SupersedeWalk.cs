using System.Text;
using System.Text.Json;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Applies ContentSuperseded events to a working set of context items during a forward walk.</summary>
/// <remarks>
/// The walk owns the mutable state of one pass over a tape: the working set of live items, the tool-call pair
/// index, and the pending calls. Content-producing event mapping stays with the caller; this type only receives
/// mapped items and applies supersede events to them. Operations apply in order — removals, part-removals,
/// cleanups, replacements — each against the working set as left by the ones before it. An operation that cannot be parsed
/// or applied is skipped and recorded on the tape as a <see cref="SemanticEventTypes.ContextExtractionIssue"/>
/// event; the walk continues.
/// </remarks>
internal sealed class SupersedeWalk
{
    private readonly IEventEmitter _emitter;
    private readonly Dictionary<int, WorkingItem> _workingSet = [];
    private readonly Dictionary<string, ToolCallPair> _callIndex = [];
    private readonly Dictionary<string, int> _openToolCalls = [];

    /// <summary>Creates a walk that records extraction issues through <paramref name="emitter"/>.</summary>
    /// <param name="emitter">The emitter for the run's stream, used to record skipped operations.</param>
    public SupersedeWalk(IEventEmitter emitter)
    {
        _emitter = emitter;
    }

    /// <summary>Adds a mapped item to the working set and records its tool-call pairing, if any.</summary>
    /// <remarks>Items built from tape events carry a seq. An item without one is a defect, not data to tolerate, so the walk fails rather than placing it.</remarks>
    /// <param name="envelope">The event the item was mapped from.</param>
    /// <param name="item">The mapped item.</param>
    /// <exception cref="InvalidOperationException">The item carries no seq.</exception>
    public void Add(EventEnvelope envelope, LlmContextItem item)
    {
        int seq = item.Seq ?? throw new InvalidOperationException(
            $"Item built from {envelope.Type} at tape position {envelope.Seq?.ToString() ?? "unknown"} carries no seq.");
        _workingSet[seq] = new WorkingItem(item, envelope.RunId);
        IndexToolCall(envelope, seq);
    }

    /// <summary>Builds the runs from the working set, ordered by sequence, preserving first-appearance run order.</summary>
    /// <returns>One run per distinct run id, each carrying its items in seq order.</returns>
    public IReadOnlyList<LlmContextRun> BuildRuns()
    {
        List<LlmContextRun> runs = [];

        foreach (IGrouping<Guid?, WorkingItem> group in _workingSet.Values
                     .OrderBy(item => item.Item.Seq)
                     .GroupBy(item => item.RunId))
        {
            List<LlmContextItem> items = group.Select(item => item.Item).ToList();
            runs.Add(new LlmContextRun
            {
                RunId = group.Key?.ToString() ?? string.Empty,
                StartSeq = items[0].Seq,
                Items = items
            });
        }

        return runs;
    }

    /// <summary>Applies one ContentSuperseded event to the working set.</summary>
    /// <remarks>
    /// Operations apply in order: removals, then part-removals, then cleanups, then replacements. Every operation resolves against
    /// the working set as left by the operations before it. A seq that is not in the working set is a no-op.
    /// The errors field of the payload is reported data and is not applied. An operation that cannot be parsed
    /// or applied is skipped and recorded on the tape as a context extraction issue; the walk continues.
    /// </remarks>
    /// <param name="envelope">The ContentSuperseded event to apply.</param>
    /// <param name="access">The stream access to read with, for resolving replacement content.</param>
    /// <param name="cancellationToken">Cancels the content reads.</param>
    public async Task ApplySupersedeAsync(
        EventEnvelope envelope,
        IEventStreamAccess access,
        CancellationToken cancellationToken)
    {
        ContentSupersededData? data = ReadContentSuperseded(envelope);
        if (data is null)
        {
            await ReportIssueAsync("unreadable_payload",
                $"ContentSuperseded at seq {envelope.Seq} carries no readable payload; the event was skipped.",
                cancellationToken);
            return;
        }

        foreach (string compact in data.Removals)
        {
            List<int>? seqs = await TryParseSeqsAsync(compact, "removals", envelope, cancellationToken);
            if (seqs is not null)
                ApplyRemovals(seqs);
        }

        await ApplyPartRemovals(data.PartRemovals, envelope, cancellationToken);

        foreach (string compact in data.Cleanups)
        {
            List<int>? seqs = await TryParseSeqsAsync(compact, "cleanups", envelope, cancellationToken);
            if (seqs is not null)
                ApplyRemovals(seqs);
        }

        foreach (SupersedeReplacement replacement in data.Replacements)
            await ApplyReplacementAsync(replacement, envelope, access, cancellationToken);
    }

    /// <summary>Reads the ContentSuperseded payload off an event's data.</summary>
    /// <remarks>
    /// Events read from the store carry their payload as a JSON element. An event whose payload is absent or
    /// does not read as a ContentSuperseded payload yields null; the caller records the event as skipped.
    /// </remarks>
    /// <param name="envelope">The ContentSuperseded event to read.</param>
    /// <returns>The payload, or null when the event carries none.</returns>
    internal static ContentSupersededData? ReadContentSuperseded(EventEnvelope envelope)
    {
        if (envelope.Data is not JsonElement element)
            return null;

        try
        {
            return element.Deserialize<ContentSupersededData>(SpondereJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Parses a compact range string, recording the entry and returning null when it does not parse.</summary>
    /// <param name="compact">The compact range string, e.g. "1-3,7".</param>
    /// <param name="field">The payload field the range came from, used in the recorded issue.</param>
    /// <param name="envelope">The event the range came from, for the recorded issue.</param>
    /// <param name="cancellationToken">Cancels the issue emission.</param>
    /// <returns>The parsed seqs, or null when the range is malformed.</returns>
    private async Task<List<int>?> TryParseSeqsAsync(
        string compact,
        string field,
        EventEnvelope envelope,
        CancellationToken cancellationToken)
    {
        try
        {
            return SeqRange.Parse(compact).ToList();
        }
        catch (FormatException exception)
        {
            await ReportIssueAsync("invalid_range",
                $"ContentSuperseded at seq {envelope.Seq}: {field} range \"{compact}\" does not parse ({exception.Message}); the entry was skipped.",
                cancellationToken);
            return null;
        }
    }

    /// <summary>Removes the targeted seqs from the working set, taking each removed tool item's pair partner with it.</summary>
    /// <remarks>Used for both removals and cleanups; the two differ only in where they come from, not in how they apply.</remarks>
    /// <param name="seqs">The seqs to remove. Seqs absent from the working set are skipped.</param>
    private void ApplyRemovals(IEnumerable<int> seqs)
    {
        foreach (int seq in seqs)
            RemoveSeq(seq);
    }

    /// <summary>Removes one seq from the working set and removes its tool-call pair partner, when the seq holds one half of a pair.</summary>
    /// <remarks>The partner removal does not cascade further; a pair is exactly two items.</remarks>
    /// <param name="seq">The seq to remove. Absent seqs are a no-op.</param>
    private void RemoveSeq(int seq)
    {
        if (!_workingSet.Remove(seq, out WorkingItem? removed))
            return;

        if (removed.Item.Properties is null)
            return;

        if (removed.Item.Properties.TryGetValue(EventDataFields.ToolCallId, out object? callIdValue) is false)
            return;

        if (callIdValue is not string callId || !_callIndex.TryGetValue(callId, out ToolCallPair? pair) || pair is null)
            return;

        int partner = pair.CallSeq == seq ? pair.ResultSeq : pair.CallSeq;
        _workingSet.Remove(partner);
    }

    /// <summary>Strips the listed content parts from each surviving item at the listed seqs.</summary>
    /// <remarks>
    /// Runs after removals, so a part-removal only applies to items still in the working set. When an item has
    /// no parts left after stripping, the item is dropped entirely. A seq that is not in the working set, or a
    /// content ref that matches no part on the item, is reported as a context extraction issue and skipped; the
    /// walk continues. Part-removals never touch an item's seq or pairing — a tool call whose image part was
    /// stripped keeps its place in the pair index.
    /// </remarks>
    /// <param name="partRemovals">The part-level removals to apply, in payload order.</param>
    /// <param name="envelope">The ContentSuperseded event the part-removals came from, for the recorded issues.</param>
    /// <param name="cancellationToken">Cancels the issue emission.</param>
    private async Task ApplyPartRemovals(
        IReadOnlyList<SupersedePartRemoval> partRemovals,
        EventEnvelope envelope,
        CancellationToken cancellationToken)
    {
        foreach (SupersedePartRemoval removal in partRemovals)
        {
            if (!_workingSet.TryGetValue(removal.Seq, out WorkingItem? working))
            {
                await ReportIssueAsync("part_removal_seq_not_found",
                    $"ContentSuperseded at seq {envelope.Seq}: part-removal targets seq {removal.Seq}, which is not in the working set; the entry was skipped.",
                    cancellationToken);
                continue;
            }

            HashSet<string> unmatched = new(removal.ContentRefs, StringComparer.Ordinal);
            List<InferenceContentPart> kept = [];
            int removed = 0;

            foreach (InferenceContentPart part in working.Item.Content)
            {
                if (unmatched.Contains(part.Entry.ContentInfo.ContentRef))
                {
                    unmatched.Remove(part.Entry.ContentInfo.ContentRef);
                    removed++;
                    continue;
                }

                kept.Add(part);
            }

            if (unmatched.Count > 0)
                await ReportIssueAsync("part_removal_content_ref_not_found",
                    $"ContentSuperseded at seq {envelope.Seq}: part-removal on seq {removal.Seq} names content reference(s) {string.Join(", ", unmatched)}, which match no part on the item; the unmatched reference(s) were skipped.",
                    cancellationToken);

            if (removed == 0)
                continue;

            if (kept.Count == 0)
            {
                _workingSet.Remove(removal.Seq);
                continue;
            }

            _workingSet[removal.Seq] = working with
            {
                Item = working.Item with { Content = kept }
            };
        }
    }

    /// <summary>Applies one replacement entry: removes the resolved range and inserts the replacement item at the tail seq.</summary>
    /// <remarks>
    /// The target range is resolved against the working set; seqs absent from the working set are skipped.
    /// The replacement item is placed at the last targeted seq. A range whose seqs are all absent still produces
    /// the replacement item. A replacement entry carries exactly one contiguous range.
    /// When the replacement's content reference is missing or does not resolve, the replacement is skipped
    /// entirely: the targeted items stay in the working set and the issue is recorded on the tape.
    /// </remarks>
    /// <param name="replacement">The replacement entry to apply.</param>
    /// <param name="envelope">The supersede event the replacement came from, for the recorded issue.</param>
    /// <param name="access">The stream access to read with, for resolving the replacement content.</param>
    /// <param name="cancellationToken">Cancels the content read.</param>
    private async Task ApplyReplacementAsync(
        SupersedeReplacement replacement,
        EventEnvelope envelope,
        IEventStreamAccess access,
        CancellationToken cancellationToken)
    {
        List<int>? targetSeqs = await TryParseSeqsAsync(replacement.Targets, "replacements", envelope, cancellationToken);
        if (targetSeqs is null)
            return;

        if (replacement.ContentRef is null)
        {
            await ReportIssueAsync("missing_content_ref",
                $"ContentSuperseded at seq {envelope.Seq}: replacement targeting \"{replacement.Targets}\" carries no content reference; the replacement was skipped.",
                cancellationToken);
            return;
        }

        ReadOnlyMemory<byte>? bytes = await access.GetContentAsync(replacement.ContentRef, cancellationToken);
        if (bytes is null)
        {
            await ReportIssueAsync("content_not_found",
                $"ContentSuperseded at seq {envelope.Seq}: content '{replacement.ContentRef}' for replacement targeting \"{replacement.Targets}\" is not in the store; the replacement was skipped.",
                cancellationToken);
            return;
        }

        int tailSeq = targetSeqs.Max();
        Guid? runId = ResolveReplacementRunId(targetSeqs);

        ApplyRemovals(targetSeqs);

        string text = Encoding.UTF8.GetString(bytes.Value.Span);
        _workingSet[tailSeq] = new WorkingItem(
            new LlmContextItem
            {
                Type = LlmContextItemTypes.SupersededContext,
                Seq = tailSeq,
                Content =
                [
                    new InferenceContentPart
                    {
                        Kind = InferencePartKind.Content,
                        Entry = new ContentEntry { ContentInfo = new ContentInfo { ContentRef = replacement.ContentRef, MediaType = MediaType.Text }, Text = text }
                    }
                ],
                Properties = new Dictionary<string, object?> { ["seq_range"] = replacement.Targets }
            },
            runId);
    }

    /// <summary>Resolves the run a replacement item belongs to.</summary>
    /// <remarks>
    /// The run of the last targeted seq still in the working set, scanning tail to head. When no targeted seq is
    /// in the working set, the run of the nearest preceding item in the working set. Null when no preceding item
    /// exists either.
    /// </remarks>
    /// <param name="targetSeqs">The seqs the replacement targets.</param>
    /// <returns>The run id for the replacement item, or null when no candidate exists.</returns>
    private Guid? ResolveReplacementRunId(IReadOnlyList<int> targetSeqs)
    {
        foreach (int seq in targetSeqs.OrderByDescending(seq => seq))
        {
            if (_workingSet.TryGetValue(seq, out WorkingItem? item))
                return item.RunId;
        }

        int floor = targetSeqs.Min();
        int? preceding = null;
        foreach (int seq in _workingSet.Keys)
        {
            if (seq < floor && (preceding is null || seq > preceding))
                preceding = seq;
        }

        return preceding is null ? null : _workingSet[preceding.Value].RunId;
    }

    /// <summary>Records the tool-call pairing for one mapped tool item.</summary>
    /// <remarks>
    /// A ToolCallRequested opens a pending call keyed by call_id; the matching ToolCallCompleted closes it into
    /// a pair in the call index. A result with no pending call is left unpaired. Items that are not tool calls
    /// are ignored.
    /// </remarks>
    /// <param name="envelope">The event the item was mapped from.</param>
    /// <param name="seq">The item's seq.</param>
    private void IndexToolCall(EventEnvelope envelope, int seq)
    {
        if (envelope.Type is not (SemanticEventTypes.ToolCallRequested or SemanticEventTypes.ToolCallCompleted))
            return;

        string? callId = EventStreamReaderNode.ReadEnvelopeDataField(envelope, EventDataFields.ToolCallId);
        if (callId is null)
            return;

        if (envelope.Type == SemanticEventTypes.ToolCallRequested)
        {
            _openToolCalls[callId] = seq;
            return;
        }

        if (_openToolCalls.Remove(callId, out int callSeq))
            _callIndex[callId] = new ToolCallPair(callSeq, seq);
    }

    /// <summary>Records an extraction issue on the tape as a context extraction issue event.</summary>
    /// <remarks>
    /// The reason is stored as content, so identical reasons dedup to one stored content entry. Recorded issues
    /// are how the walk reports skipped operations; the walk never fails on them.
    /// </remarks>
    /// <param name="kind">A short machine-readable kind, e.g. <c>invalid_range</c>.</param>
    /// <param name="message">The human-readable reason the operation was skipped.</param>
    /// <param name="cancellationToken">Cancels the emission.</param>
    private async Task ReportIssueAsync(string kind, string message, CancellationToken cancellationToken)
    {
        ContentEntry entry = ContentEntry.FromText(message);
        await _emitter.EmitAsync(
            SemanticEventTypes.ContextExtractionIssue,
            new Dictionary<string, object?> { [EventDataFields.IssueKind] = kind },
            [entry],
            cancellationToken);
    }
}

/// <summary>One live context item in the forward walk, with the run it came from.</summary>
/// <param name="Item">The mapped context item.</param>
/// <param name="RunId">The run identity from the event envelope.</param>
internal sealed record WorkingItem(LlmContextItem Item, Guid? RunId);

/// <summary>A tool call and its result, correlated by call id.</summary>
/// <param name="CallSeq">The seq of the ToolCallRequested event.</param>
/// <param name="ResultSeq">The seq of the ToolCallCompleted event.</param>
internal sealed record ToolCallPair(int CallSeq, int ResultSeq);
