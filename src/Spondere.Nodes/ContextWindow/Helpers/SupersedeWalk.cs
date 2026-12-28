using System.Text;
using System.Text.Json;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Triggers;
using Spondere.Abstractions.Types.Resources;
using Spondere.Nodes.StreamOperations;

namespace Spondere.Nodes.ContextWindow.Helpers;

/// <summary>Builds a context window from an event stream in a single forward walk.</summary>
/// <remarks>
/// The walk owns the whole read-to-window algorithm: it maps content-bearing events to items, applies
/// ContentSuperseded events against the working set, measures per-item token costs against the stream's
/// InferenceCompleted reports, and hands back the runs and the window's token count.
/// Events whose tags match the excluded tag set are skipped entirely: they produce no items, no measurement,
/// and no supersede operations, and nothing they carry reaches the window. An excluded tool-call event takes
/// its pair partner with it, so a pair is never half-excluded.
/// Operations apply in order — removals, part-removals, replacements — each against the working set
/// as left by the ones before it. An operation that cannot be parsed or applied is skipped and recorded on the
/// tape as a <see cref="SemanticEventTypes.ContextExtractionIssue"/> event; the walk continues. A content
/// reference that does not resolve is a defect: content is content-addressed and append-only, so the walk
/// fails the build rather than skipping the item.
/// The newest user input item in the working set (the anchor) is never removed, stripped, or replaced; an
/// operation targeting it is recorded as a context extraction issue and skipped.
/// A replacement is never placed inside a tool group's span; it moves to just after the group's last item.
/// After the walk, adjacent items that serialize to the same provider role are merged into one item: user with
/// user, assistant with assistant (a replacement summary included). Tool and thinking items never merge.
/// </remarks>
internal sealed class SupersedeWalk
{
    private const string ReplacementStartStamp = "[replacement start]";
    private const string ReplacementEndStamp = "[replacement end]";

    private readonly IEventEmitter _emitter;
    private readonly WindowMeasurement _measurement;
    private readonly HashSet<string> _excludedTags;
    private readonly Dictionary<int, WorkingItem> _workingSet = [];
    private readonly Dictionary<string, ToolCallPair> _callIndex = [];
    private readonly Dictionary<string, int> _openToolCalls = [];

    /// <summary>Creates a walk that records extraction issues through <paramref name="emitter"/>.</summary>
    /// <param name="emitter">The emitter for the run's stream, used to record skipped operations.</param>
    /// <param name="excludedTags">Tags whose events never reach the window; an excluded tool-call event excludes its pair partner too. Null or empty excludes nothing.</param>
    public SupersedeWalk(IEventEmitter emitter, IReadOnlyList<string>? excludedTags = null)
    {
        _emitter = emitter;
        _measurement = new WindowMeasurement();
        _excludedTags = excludedTags is null ? [] : new HashSet<string>(excludedTags, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Walks the events in order and builds the window.</summary>
    /// <param name="events">The events to walk, in append order.</param>
    /// <param name="access">The stream access, for resolving content.</param>
    /// <param name="cancellationToken">Cancels the content reads.</param>
    /// <returns>The built window, or the failure when a content reference did not resolve.</returns>
    public async Task<WindowBuildResult> ExecuteWalkAsync(
        IReadOnlyList<EventEnvelope> events,
        IEventStreamAccess access,
        CancellationToken cancellationToken)
    {
        HashSet<int> excludedSeqs = FindExcludedSeqs(events);

        foreach (EventEnvelope envelope in events)
        {
            if (IsExcluded(envelope, excludedSeqs))
                continue;

            if (envelope.Type == SemanticEventTypes.InferenceCompleted)
            {
                _measurement.MeasureInferenceCompleted(envelope);
                continue;
            }

            if (envelope.Type == SemanticEventTypes.ContentSuperseded)
            {
                await ApplySupersedeAsync(envelope, access, cancellationToken);
                continue;
            }

            (LlmContextItem? item, string? failure) = await MapEventAsync(envelope, access, cancellationToken);
            if (failure is not null)
                return WindowBuildResult.Failed(failure);
            if (item is null)
                continue;

            AddItem(envelope, item);
        }

        MergeAdjacentSameRoleItems();

        return BuildResult();
    }

    /// <summary>Adds a mapped item to the working set and records its tool-call pairing, if any.</summary>
    /// <remarks>Items built from tape events carry a seq. An item without one is a defect, not data to tolerate, so the walk fails rather than placing it.</remarks>
    /// <param name="envelope">The event the item was mapped from.</param>
    /// <param name="item">The mapped item.</param>
    /// <exception cref="InvalidOperationException">The item carries no seq.</exception>
    private void AddItem(EventEnvelope envelope, LlmContextItem item)
    {
        int seq = item.Seq ?? throw new InvalidOperationException(
            $"Item built from {envelope.Type} at tape position {envelope.Seq?.ToString() ?? "unknown"} carries no seq.");
        long estimated = ContextEstimates.EstimateItemCost(item);
        _workingSet[seq] = new WorkingItem(item with { TokenCost = ClampCost(estimated) }, envelope.RunId);
        _measurement.AddItem(seq, estimated);
        IndexToolCall(envelope, seq);
    }

    /// <summary>Settles the item costs and builds the runs from the working set.</summary>
    /// <remarks>An item in the working set with no settled cost is a defect; the walk throws rather than ship one.</remarks>
    /// <returns>The runs and the window's token count.</returns>
    /// <exception cref="InvalidOperationException">An item in the working set has no settled cost.</exception>
    private WindowBuildResult BuildResult()
    {
        IReadOnlyDictionary<int, int> costs = _measurement.SettleItemCosts();

        foreach (KeyValuePair<int, WorkingItem> entry in _workingSet.ToList())
        {
            if (!costs.TryGetValue(entry.Key, out int cost))
                throw new InvalidOperationException($"No settled cost for the item at seq {entry.Key}.");

            _workingSet[entry.Key] = entry.Value with
            {
                Item = entry.Value.Item with { TokenCost = cost }
            };
        }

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

        return WindowBuildResult.Succeeded(runs, _measurement.ComputeTokenCount(), _measurement.UnmeasuredCost());
    }

    /// <summary>Resolves one content-bearing event's payload to a context item.</summary>
    /// <remarks>
    /// An event carrying no content resolves to no item. A content reference that does not resolve is a defect:
    /// the content is content-addressed and append-only, so a dangling reference means the store lost content.
    /// The failure message names the reference.
    /// </remarks>
    /// <param name="envelope">The event to map.</param>
    /// <param name="access">The stream access to read with, for resolving content.</param>
    /// <param name="cancellationToken">Cancels the content reads.</param>
    /// <returns>The mapped item and no failure, or null item and the failure message.</returns>
    private async Task<(LlmContextItem? Item, string? Failure)> MapEventAsync(
        EventEnvelope envelope,
        IEventStreamAccess access,
        CancellationToken cancellationToken)
    {
        if (!EventStreamReaderNode.TryGetContentInfos(envelope, out IReadOnlyList<ContentInfo> infos))
            return (null, null);

        List<InferenceContentPart> parts = new(infos.Count + 1);
        string? text = null;

        foreach (ContentInfo info in infos)
        {
            ReadOnlyMemory<byte>? content = await access.GetContentAsync(info.ContentRef, cancellationToken);
            if (content is null)
                return (null, $"Content '{info.ContentRef}' not found; the Event Stream references a content entry that is not in the store.");

            foreach (InferenceContentPart part in BuildParts(info, content.Value))
            {
                if (text is null && part.Entry.Text is { } partText)
                    text = partText;
                parts.Add(part);
            }
        }

        return (BuildItem(envelope, parts, text), null);
    }

    /// <summary>Resolves one content entry's bytes to the inference content parts for it.</summary>
    /// <remarks>
    /// An entry with a file name is headed by a <c>[File: name]</c> marker so the model can tell which file a
    /// part came from and where one attachment ends and the next begins; the marker carries the name only,
    /// never a path. A text entry carries the marker inline ahead of its text; a binary entry is preceded by a
    /// marker text part. Entries without a file name pass through as one part.
    /// </remarks>
    /// <param name="info">The content entry's identity and type metadata, as recorded on the envelope.</param>
    /// <param name="bytes">The resolved content bytes.</param>
    /// <returns>The parts for the entry: one for entries without a file name, two for a binary entry with one.</returns>
    private static IEnumerable<InferenceContentPart> BuildParts(ContentInfo info, ReadOnlyMemory<byte> bytes)
    {
        if (info.MediaType == MediaType.Text)
        {
            string decoded = Encoding.UTF8.GetString(bytes.Span);
            string text = info.FileName is { } fileName ? $"[File: {fileName}]\n{decoded}" : decoded;
            yield return new InferenceContentPart
            {
                Kind = InferencePartKind.Content,
                Entry = new ContentEntry { ContentInfo = info, Text = text }
            };
            yield break;
        }

        if (info.FileName is { } name)
            yield return new InferenceContentPart
            {
                Kind = InferencePartKind.Content,
                Entry = ContentEntry.FromText($"[File: {name}]")
            };

        yield return new InferenceContentPart
        {
            Kind = InferencePartKind.Content,
            Entry = new ContentEntry { ContentInfo = info, Bytes = bytes }
        };
    }

    /// <summary>Maps one content-bearing event to a context item.</summary>
    /// <remarks>
    /// Each content entry on the event becomes one content part; text entries carry decoded text and binary
    /// entries carry bytes with their media type and file format. Tool call and tool result items carry their
    /// structured fields (id, name, arguments) in the item's
    /// <see cref="LlmContextItem.Properties"/> bag, read from the event's payload and the first text part, so an
    /// adapter can rebuild the provider's tool-call shape.
    /// </remarks>
    /// <param name="envelope">The event to map.</param>
    /// <param name="parts">The resolved content parts, in the envelope's content order.</param>
    /// <param name="text">The first text part's text, or null when the event carries no text part.</param>
    /// <returns>The context item, or null when the event contributes nothing to the context window.</returns>
    private LlmContextItem? BuildItem(EventEnvelope envelope, IReadOnlyList<InferenceContentPart> parts, string? text)
    {
        string? itemType = ItemType(envelope);
        if (itemType is null)
            return null;

        long estimate = 0;
        foreach (InferenceContentPart part in parts)
            estimate += ContextEstimates.EstimatePartCost(part);

        return new LlmContextItem
        {
            Type = itemType,
            Seq = envelope.Seq is null ? null : (int)envelope.Seq,
            Content = parts,
            LoopIteration = envelope.LoopContext.GetLoopIteration(),
            Properties = ReadToolProperties(envelope, itemType, text),
            TokenCost = ClampCost(estimate)
        };
    }

    /// <summary>Reads the structured tool fields for a tool call or tool result item.</summary>
    /// <remarks>
    /// The tool call id and name ride the event's payload; the arguments ride the content, which is the
    /// serialized ToolCall record. A field that is absent stays absent rather than being written as null, so
    /// the adapter can tell a missing id from an empty one.
    /// </remarks>
    /// <param name="envelope">The event to read.</param>
    /// <param name="itemType">The mapped item type.</param>
    /// <param name="text">The event's first text part, or null when the event has no text part.</param>
    /// <returns>The properties bag for a tool item, or null for any other item type.</returns>
    private static IReadOnlyDictionary<string, object?>? ReadToolProperties(EventEnvelope envelope, string itemType, string? text)
    {
        if (itemType != LlmContextItemTypes.ToolCall && itemType != LlmContextItemTypes.ToolResult)
            return null;

        Dictionary<string, object?> properties = new(StringComparer.Ordinal);

        string? id = EventStreamReaderNode.ReadEnvelopeDataField(envelope, EventDataFields.ToolCallId);
        if (id is not null)
            properties["tool_call_id"] = id;

        string? name = EventStreamReaderNode.ReadEnvelopeDataField(envelope, EventDataFields.ToolName);
        if (name is not null)
            properties["tool_name"] = name;

        if (itemType == LlmContextItemTypes.ToolCall && text is not null)
        {
            string? arguments = ReadToolCallArguments(text);
            if (arguments is not null)
                properties["arguments"] = arguments;
        }

        return properties.Count > 0 ? properties : null;
    }

    /// <summary>Reads the arguments out of a serialized ToolCall record.</summary>
    /// <remarks>
    /// The content of a ToolCallRequested event is the serialized ToolCall, whose arguments member is a JSON
    /// string. When the content is not a JSON object, or carries no arguments, the arguments are taken to be
    /// the content itself only when it parses as a JSON object; otherwise null.
    /// </remarks>
    private static string? ReadToolCallArguments(string text)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return null;

            if (document.RootElement.TryGetProperty("arguments", out JsonElement arguments))
                return arguments.ValueKind == JsonValueKind.String ? arguments.GetString() : arguments.GetRawText();

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Resolves the conventional item type for a content-bearing event.</summary>
    /// <remarks>
    /// A trigger event contributes only when its trigger key names the chat projection's message input or an
    /// agent instance message; a trigger from any other control or source contributes nothing.
    /// Tag-based exclusion happens before this point; this maps event type to item type only.
    /// </remarks>
    /// <param name="envelope">The event to resolve.</param>
    /// <returns>The conventional item type, or null when the event contributes nothing to the context window.</returns>
    private static string? ItemType(EventEnvelope envelope) => envelope.Type switch
    {
        SemanticEventTypes.TriggerInputReceived => GetUserInputType(envelope),

        SemanticEventTypes.InstructionInserted => LlmContextItemTypes.UserInput,

        SemanticEventTypes.InferenceContent or SemanticEventTypes.InferencePartial => LlmContextItemTypes.AssistantResponse,

        SemanticEventTypes.ThinkingContent or SemanticEventTypes.ThinkingPartial or SemanticEventTypes.ThinkingEncrypted => LlmContextItemTypes.Thinking,

        SemanticEventTypes.ToolCallRequested => LlmContextItemTypes.ToolCall,

        SemanticEventTypes.ToolCallCompleted => LlmContextItemTypes.ToolResult,

        _ => null
    };

    /// <summary>Resolves the item type for a trigger event from the key its control or caller carried.</summary>
    /// <param name="envelope">The trigger event to resolve.</param>
    /// <returns>The user input item type when the key names the message input or an agent instance message; null otherwise.</returns>
    private static string? GetUserInputType(EventEnvelope envelope) =>
        EventStreamReaderNode.ReadEnvelopeDataField(envelope, EventDataFields.TriggerKey) is TriggerKeys.MessageInput or TriggerKeys.InstanceMessage
            ? LlmContextItemTypes.UserInput
            : null;

    /// <summary>Applies one ContentSuperseded event to the working set.</summary>
    /// <remarks>
    /// Operations apply in order: removals, then part-removals, then replacements. Every operation resolves against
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

        int? anchor = FindAnchorSeq();

        foreach (string compact in data.Removals)
        {
            List<int>? seqs = await TryParseSeqsAsync(compact, "removals", envelope, cancellationToken);
            if (seqs is not null)
                await ApplyItemRemovalsAsync(seqs, anchor, "removals", envelope, cancellationToken);
        }

        await ApplyPartRemovals(data.PartRemovals, anchor, envelope, cancellationToken);

        foreach (SupersedeReplacement replacement in data.Replacements)
            await ApplyReplacementAsync(replacement, anchor, envelope, access, cancellationToken);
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

    /// <summary>Collects the seqs of events whose tags match the excluded set, plus the untagged pair partners of excluded tool-call events.</summary>
    /// <remarks>
    /// Exclusion is pair-atomic for tool calls: a call and its result are removed together even when only one
    /// of them carries an excluded tag. ContentSuperseded events are never excluded, whatever their tags, so a
    /// directive written by an excluded pass still applies. Events without a seq cannot be matched and are kept.
    /// </remarks>
    /// <param name="events">The events to scan, in append order.</param>
    /// <returns>The seqs to skip during the walk.</returns>
    private HashSet<int> FindExcludedSeqs(IReadOnlyList<EventEnvelope> events)
    {
        HashSet<int> excluded = [];
        if (_excludedTags.Count == 0)
            return excluded;

        Dictionary<string, List<int>> toolEventSeqs = new(StringComparer.Ordinal);

        foreach (EventEnvelope envelope in events)
        {
            if (envelope.Seq is not long seq)
                continue;

            if (envelope.Type == SemanticEventTypes.ToolCallRequested || envelope.Type == SemanticEventTypes.ToolCallCompleted)
            {
                string? callId = EventStreamReaderNode.ReadEnvelopeDataField(envelope, EventDataFields.ToolCallId);
                if (callId is not null)
                {
                    if (!toolEventSeqs.TryGetValue(callId, out List<int>? list))
                    {
                        list = [];
                        toolEventSeqs[callId] = list;
                    }
                    list.Add((int)seq);
                }
            }

            if (envelope.Type == SemanticEventTypes.ContentSuperseded)
                continue;

            if (EventDataReader.ReadTags(envelope).Any(_excludedTags.Contains))
                excluded.Add((int)seq);
        }

        foreach (List<int> pair in toolEventSeqs.Values)
        {
            if (pair.Count > 1 && pair.Any(excluded.Contains))
                foreach (int seq in pair)
                    excluded.Add(seq);
        }

        return excluded;
    }

    /// <summary>Whether an envelope is skipped for carrying an excluded tag.</summary>
    private bool IsExcluded(EventEnvelope envelope, HashSet<int> excludedSeqs)
        => envelope.Seq is long seq && excludedSeqs.Contains((int)seq);

    /// <summary>Resolves the anchor: the newest user-input item in the working set.</summary>
    /// <remarks>The anchor is the newest user input item; removing or rewriting it leaves the window with no instruction. Null when the working set carries no user input.</remarks>
    /// <returns>The seq of the newest user-input item, or null when there is none.</returns>
    private int? FindAnchorSeq()
    {
        int? anchor = null;
        foreach (KeyValuePair<int, WorkingItem> entry in _workingSet)
        {
            if (entry.Value.Item.Type != LlmContextItemTypes.UserInput)
                continue;
            if (anchor is null || entry.Key > anchor)
                anchor = entry.Key;
        }

        return anchor;
    }

    /// <summary>Removes whole items from the working set, taking each removed tool item's pair partner with it.</summary>
    /// <remarks>The anchor, when one is set, is skipped and recorded as a context extraction issue; the rest apply.</remarks>
    /// <param name="seqs">The seqs to remove. Seqs absent from the working set are skipped.</param>
    /// <param name="anchor">The anchor seq, never removed. Null when the working set carries no user input.</param>
    /// <param name="source">The payload field the seqs came from, used in the recorded issue.</param>
    /// <param name="envelope">The ContentSuperseded event the removals came from, for the recorded issue.</param>
    /// <param name="cancellationToken">Cancels the issue emission.</param>
    private async Task ApplyItemRemovalsAsync(IEnumerable<int> seqs, int? anchor, string source, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        foreach (int seq in seqs)
        {
            if (anchor is not null && seq == anchor.Value)
            {
                await ReportIssueAsync("anchor_protected",
                    $"ContentSuperseded at seq {envelope.Seq}: {source} target seq {seq}, the newest user input; the removal was skipped.",
                    cancellationToken);
                continue;
            }

            RemoveItem(seq);
        }
    }

    /// <summary>Removes one item from the working set and removes its tool-call pair partner, when the item is one half of a pair.</summary>
    /// <remarks>The partner removal does not cascade further; a pair is exactly two items. Both removals are reported to the measurement.</remarks>
    /// <param name="seq">The seq to remove. Absent seqs are a no-op.</param>
    private void RemoveItem(int seq)
    {
        if (!_workingSet.Remove(seq, out WorkingItem? removed))
            return;

        _measurement.RemoveItem(seq);

        if (removed.Item.Properties is null)
            return;

        if (removed.Item.Properties.TryGetValue(EventDataFields.ToolCallId, out object? callIdValue) is false)
            return;

        if (callIdValue is not string callId || !_callIndex.TryGetValue(callId, out ToolCallPair? pair) || pair is null)
            return;

        int partner = pair.CallSeq == seq ? pair.ResultSeq : pair.CallSeq;
        if (_workingSet.Remove(partner))
            _measurement.RemoveItem(partner);
    }

    /// <summary>Strips the listed content parts from each surviving item at the listed seqs.</summary>
    /// <remarks>
    /// Runs after removals, so a part-removal only applies to items still in the working set. When an item has
    /// no parts left after stripping, the item is dropped entirely and the measurement is told the item
    /// is gone; otherwise the stripped parts' share of the item's current cost is subtracted. A seq that is not
    /// in the working set, or a content ref that matches no part on the item, is reported as a context extraction
    /// issue and skipped; the walk continues. Part-removals never touch an item's seq or pairing — a tool call
    /// whose image part was stripped keeps its place in the pair index.
    /// </remarks>
    /// <param name="partRemovals">The part-level removals to apply, in payload order.</param>
    /// <param name="anchor">The anchor seq. A part-removal on the anchor is skipped and recorded as a context extraction issue. Null when the working set carries no user input.</param>
    /// <param name="envelope">The ContentSuperseded event the part-removals came from, for the recorded issues.</param>
    /// <param name="cancellationToken">Cancels the issue emission.</param>
    private async Task ApplyPartRemovals(
        IReadOnlyList<SupersedePartRemoval> partRemovals,
        int? anchor,
        EventEnvelope envelope,
        CancellationToken cancellationToken)
    {
        foreach (SupersedePartRemoval removal in partRemovals)
        {
            if (anchor is not null && removal.Seq == anchor.Value)
            {
                await ReportIssueAsync("anchor_protected",
                    $"ContentSuperseded at seq {envelope.Seq}: part-removal targets seq {anchor.Value}, the newest user input; the entry was skipped.",
                    cancellationToken);
                continue;
            }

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
            long removedShare = 0;
            long itemShareTotal = working.Item.Content.Sum(ContextEstimates.EstimatePartCost);

            foreach (InferenceContentPart part in working.Item.Content)
            {
                if (unmatched.Contains(part.Entry.ContentInfo.ContentRef))
                {
                    unmatched.Remove(part.Entry.ContentInfo.ContentRef);
                    removed++;
                    removedShare += ContextEstimates.EstimatePartCost(part);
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
                _measurement.RemoveItem(removal.Seq);
                continue;
            }

            long share = ContextEstimates.ShareOfItemCost(_measurement.CostOf(removal.Seq), removedShare, itemShareTotal);
            if (share > 0)
                _measurement.SubtractPartCost(removal.Seq, share);

            _workingSet[removal.Seq] = working with
            {
                Item = working.Item with { Content = kept }
            };
        }
    }

    /// <summary>Applies one replacement entry: removes the resolved range and inserts the replacement item at the tail seq, or just after a tool group's span when the tail falls inside one.</summary>
    /// <remarks>
    /// The target range is resolved against the working set; seqs absent from the working set are skipped.
    /// The replacement item is placed at the last targeted seq, moved past any tool group's span when the tail
    /// falls inside one. A range whose seqs are all absent still produces
    /// the replacement item. A replacement entry carries exactly one contiguous range.
    /// When the replacement's content reference is missing or does not resolve, the replacement is skipped
    /// entirely: the targeted items stay in the working set and the issue is recorded on the tape.
    /// </remarks>
    /// <param name="replacement">The replacement entry to apply.</param>
    /// <param name="anchor">The anchor seq. A replacement range that includes the anchor is skipped whole and recorded as a context extraction issue. Null when the working set carries no user input.</param>
    /// <param name="envelope">The supersede event the replacement came from, for the recorded issue.</param>
    /// <param name="access">The stream access to read with, for resolving the replacement content.</param>
    /// <param name="cancellationToken">Cancels the content read.</param>
    private async Task ApplyReplacementAsync(
        SupersedeReplacement replacement,
        int? anchor,
        EventEnvelope envelope,
        IEventStreamAccess access,
        CancellationToken cancellationToken)
    {
        List<int>? targetSeqs = await TryParseSeqsAsync(replacement.Targets, "replacements", envelope, cancellationToken);
        if (targetSeqs is null)
            return;

        if (anchor is not null && targetSeqs.Contains(anchor.Value))
        {
            await ReportIssueAsync("anchor_protected",
                $"ContentSuperseded at seq {envelope.Seq}: replacement targeting \"{replacement.Targets}\" includes seq {anchor.Value}, the newest user input; the replacement was skipped.",
                cancellationToken);
            return;
        }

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

        await ApplyItemRemovalsAsync(targetSeqs, anchor, "replacements", envelope, cancellationToken);

        int placementSeq = ClampOutOfToolGroup(tailSeq);

        string text = Encoding.UTF8.GetString(bytes.Value.Span);
        InferenceContentPart contentPart = new()
        {
            Kind = InferencePartKind.Content,
            Entry = new ContentEntry { ContentInfo = new ContentInfo { ContentRef = replacement.ContentRef, MediaType = MediaType.Text }, Text = text }
        };
        long estimated = ContextEstimates.EstimatePartCost(contentPart);
        LlmContextItem item = new()
        {
            Type = LlmContextItemTypes.SupersededContext,
            Seq = placementSeq,
            Content = [contentPart],
            Properties = new Dictionary<string, object?> { ["seq_range"] = replacement.Targets },
            TokenCost = ClampCost(estimated)
        };
        _workingSet[placementSeq] = new WorkingItem(item, runId);
        _measurement.AddItem(placementSeq, estimated);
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

    /// <summary>Moves a replacement's placement seq out of a tool group's span.</summary>
    /// <remarks>
    /// A replacement must never land between a tool-calls assistant message and its tool results. A maximal run
    /// of consecutive tool-call and tool-result items is one group's span; a placement strictly inside a span is
    /// moved to the smallest free seq above the group's last item. A placement before a group's first item or
    /// after its last is kept as is.
    /// </remarks>
    /// <param name="placementSeq">The tail seq the replacement would occupy.</param>
    /// <returns>The seq the replacement is placed at, which is <paramref name="placementSeq"/> when it is not inside a group.</returns>
    private int ClampOutOfToolGroup(int placementSeq)
    {
        List<int> ordered = [.. _workingSet.Keys.OrderBy(seq => seq)];
        int index = 0;
        while (index < ordered.Count)
        {
            if (!IsToolItem(ordered[index]))
            {
                index++;
                continue;
            }

            int end = index;
            while (end + 1 < ordered.Count && IsToolItem(ordered[end + 1]))
                end++;

            if (ordered[index] < placementSeq && placementSeq <= ordered[end])
                return NextFreeSeq(ordered[end] + 1);

            index = end + 1;
        }

        return placementSeq;
    }

    /// <summary>Whether the item at <paramref name="seq"/> is a tool-call or tool-result item.</summary>
    private bool IsToolItem(int seq)
        => _workingSet.TryGetValue(seq, out WorkingItem? item)
            && item.Item.Type is LlmContextItemTypes.ToolCall or LlmContextItemTypes.ToolResult;

    /// <summary>Returns the smallest seq at or above <paramref name="start"/> that is free in the working set.</summary>
    /// <remarks>Seqs are tape positions and events are walked in append order, so a seq at or below the current event's seq is free forever once it is free now; no later event reuses it. When the first slots after a tool group are taken, the placement moves forward past them rather than disturb existing items.</remarks>
    private int NextFreeSeq(int start)
    {
        int seq = start;
        while (_workingSet.ContainsKey(seq))
            seq++;
        return seq;
    }

    /// <summary>Merges adjacent items that serialize to the same provider role.</summary>
    /// <remarks>
    /// User-role items merge with each other, and assistant-role items merge with each other (an assistant
    /// response and a replacement summary are both assistant role). Tool items and thinking items never merge;
    /// they break the adjacency chain. A merged item keeps the max seq and the run of its max-seq member,
    /// sums the members' token costs (reconciled with the measurement), and concatenates content in order.
    /// Replacement summary segments wrapped in a merged item are delimited by
    /// <c>[replacement start]</c> / <c>[replacement end]</c>; one pair per replacement segment.
    /// </remarks>
    private void MergeAdjacentSameRoleItems()
    {
        if (_workingSet.Count < 2)
            return;

        List<WorkingItem> ordered = [.. _workingSet.Values.OrderBy(item => item.Item.Seq)];
        List<WorkingItem> merged = new(ordered.Count);
        WorkingItem current = ordered[0];

        foreach (WorkingItem next in ordered.Skip(1))
        {
            string? role = MergeRole(current.Item.Type);
            if (role is not null && MergeRole(next.Item.Type) == role)
                current = MergeWorkingItems(current, next);
            else
            {
                merged.Add(current);
                current = next;
            }
        }

        merged.Add(current);

        _workingSet.Clear();
        foreach (WorkingItem item in merged)
            _workingSet[item.Item.Seq!.Value] = item;
    }

    /// <summary>The merge class of an item type, or null when the type never merges.</summary>
    private static string? MergeRole(string type) => type switch
    {
        LlmContextItemTypes.UserInput => "user",
        LlmContextItemTypes.AssistantResponse or LlmContextItemTypes.SupersededContext => "assistant",
        _ => null
    };

    /// <summary>Merges two adjacent same-role items into the later one, per the merge rules.</summary>
    /// <remarks><paramref name="later"/> holds the higher seq; it survives as the merged item. <paramref name="earlier"/> is absorbed.</remarks>
    private WorkingItem MergeWorkingItems(WorkingItem earlier, WorkingItem later)
    {
        List<InferenceContentPart> content = new(earlier.Item.Content.Count + later.Item.Content.Count);
        AppendMergedParts(content, earlier.Item);
        AppendMergedParts(content, later.Item);

        string type;
        if (MergeRole(later.Item.Type) == "user")
            type = LlmContextItemTypes.UserInput;
        else if (earlier.Item.Type == LlmContextItemTypes.SupersededContext && later.Item.Type == LlmContextItemTypes.SupersededContext)
            type = LlmContextItemTypes.SupersededContext;
        else
            type = LlmContextItemTypes.AssistantResponse;

        LlmContextItem merged = new()
        {
            Type = type,
            Seq = later.Item.Seq,
            Content = content,
            LoopIteration = later.Item.LoopIteration ?? earlier.Item.LoopIteration,
            Properties = later.Item.Properties ?? earlier.Item.Properties,
            TokenCost = ClampCost((long)earlier.Item.TokenCost + later.Item.TokenCost)
        };

        _measurement.MergeItems(later.Item.Seq!.Value, [earlier.Item.Seq!.Value]);
        return new WorkingItem(merged, later.RunId);
    }

    /// <summary>Appends an item's parts to a merged content list, wrapping replacement summary segments in boundary stamps.</summary>
    /// <remarks>A part already carrying the start stamp is left alone, so repeated merges do not double-wrap a segment.</remarks>
    private static void AppendMergedParts(List<InferenceContentPart> content, LlmContextItem item)
    {
        bool isReplacement = item.Type == LlmContextItemTypes.SupersededContext;
        foreach (InferenceContentPart part in item.Content)
        {
            if (!isReplacement || part.Entry.Text is not { } text || text.StartsWith(ReplacementStartStamp, StringComparison.Ordinal))
            {
                content.Add(part);
                continue;
            }

            content.Add(part with
            {
                Entry = ContentEntry.FromText($"{ReplacementStartStamp}\n{text}\n{ReplacementEndStamp}", part.Entry.ContentInfo.FileName)
            });
        }
    }

    /// <summary>Clamps an estimated cost to the <see cref="LlmContextItem.TokenCost"/> range.</summary>
    /// <param name="cost">The cost to clamp.</param>
    /// <returns>The cost as an int in <c>[0, <see cref="int.MaxValue"/>]</c>.</returns>
    private static int ClampCost(long cost) => (int)Math.Min(Math.Max(cost, 0), int.MaxValue);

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

/// <summary>The outcome of a full walk.</summary>
/// <remarks>Exactly one of <see cref="Runs"/> or <see cref="Failure"/> is set.</remarks>
internal sealed record WindowBuildResult
{
    /// <summary>The runs built from the working set. Null when <see cref="Failure"/> is set.</summary>
    public IReadOnlyList<LlmContextRun>? Runs { get; init; }

    /// <summary>The window's token count. Meaningful only when <see cref="Runs"/> is set.</summary>
    public long TokenCount { get; init; }

    /// <summary>The portion of <see cref="TokenCount"/> attributable to items no measured report has settled.</summary>
    public long EstimatedTokenCount { get; init; }

    /// <summary>The failure when a content reference did not resolve; null otherwise.</summary>
    public string? Failure { get; init; }

    /// <summary>Creates a successful result.</summary>
    public static WindowBuildResult Succeeded(IReadOnlyList<LlmContextRun> runs, long tokenCount, long estimatedTokenCount)
        => new() { Runs = runs, TokenCount = tokenCount, EstimatedTokenCount = estimatedTokenCount };

    /// <summary>Creates a failed result.</summary>
    public static WindowBuildResult Failed(string failure)
        => new() { Failure = failure };
}

/// <summary>One live context item in the forward walk, with the run it came from.</summary>
/// <param name="Item">The mapped context item.</param>
/// <param name="RunId">The run identity from the event envelope.</param>
internal sealed record WorkingItem(LlmContextItem Item, Guid? RunId);

/// <summary>A tool call and its result, correlated by call id.</summary>
/// <param name="CallSeq">The seq of the ToolCallRequested event.</param>
/// <param name="ResultSeq">The seq of the ToolCallCompleted event.</param>
internal sealed record ToolCallPair(int CallSeq, int ResultSeq);
