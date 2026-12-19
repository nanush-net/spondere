using System.Text.Json;
using Spondere.Core;
using Spondere.Abstractions.Events;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>An append-only JSON Lines store for one event stream.</summary>
/// <remarks>
/// The store is the stream's single appender. The stream-created event is written at creation time through
/// initialization rather than lazily on the first append. Every event takes the next sequence number from the
/// shared server-global sequencer, so one authoritative order spans all streams.
/// A file left by a prior boot is detected, and the stream-created event is not written again. Every append
/// flushes to disk before it returns, so the confirmation the engine awaits is durable.
/// </remarks>
internal sealed class FileEventStreamStore : IEventStreamStore
{
    private readonly string _eventStreamId;
    private readonly EventSequencer _sequencer;
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    private bool _streamCreated;

    internal FileEventStreamStore(string eventStreamId, string rootDirectory, EventSequencer sequencer)
    {
        _eventStreamId = eventStreamId;
        _sequencer = sequencer;

        FilePath = Path.Combine(rootDirectory, $"{_eventStreamId}.jsonl");
    }

    /// <summary>The path of the stream's tape file.</summary>
    internal string FilePath { get; }

    /// <summary>Writes the stream-created event as the tape's first event.</summary>
    /// <remarks>Called at creation time. A tape that already exists belongs to a prior boot, so the stream is already initialized and this does nothing.</remarks>
    /// <param name="instanceRef">Id of the instance the stream was created from.</param>
    /// <param name="projectRef">Id of the project the stream was created in.</param>
    /// <param name="cancellationToken">Cancels the initialization.</param>
    internal async Task InitializeAsync(
        string streamId,
        string instanceRef,
        string projectRef,
        CancellationToken cancellationToken)
    {
        if (File.Exists(FilePath))
        {
            _streamCreated = true;
            return;
        }

        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            if (File.Exists(FilePath))
            {
                _streamCreated = true;
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);

            long birthSeq = await _sequencer.Next(cancellationToken);
            EventEnvelope streamCreated = CreateStreamCreatedEnvelope(birthSeq, streamId, instanceRef, projectRef);

            await using FileStream file = new(FilePath, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            await using StreamWriter writer = new(file);

            string line = JsonSerializer.Serialize(streamCreated, SpondereJson.Options);
            await writer.WriteLineAsync(line.AsMemory(), cancellationToken);
            await writer.FlushAsync(cancellationToken);

            file.Flush(flushToDisk: true);

            _streamCreated = true;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Appends one event to the stream.</summary>
    /// <remarks>
    /// The event takes the next sequence number from the shared sequencer, and the line is flushed to disk
    /// before this returns. A tape left by a prior boot is recognized, and the stream-created event is not
    /// written again.
    /// </remarks>
    /// <param name="eventStreamId">Id of the stream to append to. Must be the stream this store serves.</param>
    /// <param name="envelope">The event to append.</param>
    /// <param name="cancellationToken">Cancels the append.</param>
    /// <returns>The appended event, carrying the assigned sequence number. Never null.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="eventStreamId"/> names a different stream.</exception>
    public async ValueTask<EventEnvelope> AppendAsync(string eventStreamId, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (eventStreamId != _eventStreamId)
            throw new InvalidOperationException($"Store serves event stream '{_eventStreamId}', append targeted '{eventStreamId}'.");

        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            if (!_streamCreated && File.Exists(FilePath))
                _streamCreated = true;

            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);

            await using FileStream file = new(FilePath, FileMode.Append, FileAccess.Write, FileShare.Read);
            await using StreamWriter writer = new(file);

            EventEnvelope persisted = WithSeq(envelope, await _sequencer.Next(cancellationToken));

            string line = JsonSerializer.Serialize(persisted, SpondereJson.Options);
            await writer.WriteLineAsync(line.AsMemory(), cancellationToken);
            await writer.FlushAsync(cancellationToken);

            file.Flush(flushToDisk: true);

            return persisted;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    /// <summary>Reads the last event of the stream.</summary>
    /// <param name="eventStreamId">Id of the stream to read. Must be the stream this store serves.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The last serialized event line, or null when the tape is empty or does not exist.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="eventStreamId"/> names a different stream.</exception>
    public ValueTask<string?> ReadLastAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        if (eventStreamId != _eventStreamId)
            throw new InvalidOperationException($"Store serves event stream '{_eventStreamId}', read targeted '{eventStreamId}'.");

        if (!File.Exists(FilePath))
            return new((string?)null);

        string[] lines = ReadTailLines(FilePath);
        return new(lines.Length == 0 ? null : lines[^1]);
    }

    /// <summary>Reads the stream's events after a sequence number.</summary>
    /// <param name="eventStreamId">Id of the stream to read. Must be the stream this store serves.</param>
    /// <param name="seq">Sequence number to read after.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The serialized events after the sequence number, in append order. Empty when none follow or the tape does not exist. Never null.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="eventStreamId"/> names a different stream.</exception>
    public ValueTask<IReadOnlyList<string>> ReadAfterAsync(string eventStreamId, long seq, CancellationToken cancellationToken)
    {
        if (eventStreamId != _eventStreamId)
            throw new InvalidOperationException($"Store serves event stream '{_eventStreamId}', read targeted '{eventStreamId}'.");

        if (!File.Exists(FilePath))
            return new(Array.Empty<string>());

        List<string> lines = new();

        foreach (string line in ReadCompleteLines(FilePath))
        {
            if (TryExtractSeq(line, out long lineSeq) && lineSeq > seq)
                lines.Add(line);
        }

        return new((IReadOnlyList<string>)lines);
    }

    /// <summary>Reads every event of the stream.</summary>
    /// <param name="eventStreamId">Id of the stream to read. Must be the stream this store serves.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The stream's serialized events, in append order. Empty when the tape does not exist. Never null.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="eventStreamId"/> names a different stream.</exception>
    public ValueTask<IReadOnlyList<string>> ReadAllAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        if (eventStreamId != _eventStreamId)
            throw new InvalidOperationException($"Store serves event stream '{_eventStreamId}', read targeted '{eventStreamId}'.");

        if (!File.Exists(FilePath))
            return new(Array.Empty<string>());

        return new((IReadOnlyList<string>)ReadCompleteLines(FilePath));
    }

    /// <summary>Reads the highest sequence number present across every stream tape.</summary>
    /// <remarks>
    /// One tail read per tape file, because the tip carries the stream's highest sequence number and appends
    /// are ordered, so history depth is never read. The composition derives the boot floor from this value.
    /// </remarks>
    /// <param name="root">The data root to scan.</param>
    /// <returns>The highest sequence number found, or 0 when no tape holds one.</returns>
    internal static long RecoverMaxSeq(string root)
    {
        long max = 0;

        if (!Directory.Exists(root))
            return max;

        foreach (string filePath in Directory.EnumerateFiles(root, "*.jsonl", SearchOption.AllDirectories))
            max = Math.Max(max, ReadTailSeq(filePath));

        return max;
    }

    /// <summary>Reads the sequence number of the last parsable line in a tape file.</summary>
    /// <remarks>
    /// Lines are ordered, so the last parsable line carries the stream's highest sequence number. A torn tail
    /// from a crash during an append loses that number, and the cursor still holds it.
    /// </remarks>
    /// <param name="filePath">Path of the tape file.</param>
    /// <returns>The highest sequence number in the file, or 0 when no line carries one.</returns>
    private static long ReadTailSeq(string filePath)
    {
        string[] lines = ReadTailLines(filePath);

        for (int i = lines.Length - 1; i >= 0; i--)
        {
            if (TryExtractSeq(lines[i], out long seq))
                return seq;
        }

        return 0;
    }

    /// <summary>Reads the complete (newline-terminated) lines of the tape.</summary>
    /// <remarks>
    /// An append in flight is not newline-terminated until it completes, so a final unterminated line is either an
    /// in-flight write or crash debris, never a complete event. It is dropped; the next read picks the event up.
    /// </remarks>
    /// <param name="filePath">Path of the tape file.</param>
    /// <returns>The trimmed, non-empty, newline-terminated lines. Empty when the file is empty or holds only an unterminated line.</returns>
    private static List<string> ReadCompleteLines(string filePath)
    {
        string text = File.ReadAllText(filePath);
        List<string> lines = [.. text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

        if (lines.Count > 0 && !text.EndsWith('\n'))
            lines.RemoveAt(lines.Count - 1);

        return lines;
    }

    /// <summary>Reads the non-empty lines of a tape's tail window.</summary>
    /// <remarks>The tail window bounds the read, so the cost is independent of the tape's length. A torn first line of the window is possible and the caller decides what that means. The final line is returned only when it is newline-terminated.</remarks>
    /// <param name="filePath">Path of the tape file.</param>
    /// <returns>The trimmed, non-empty, newline-terminated lines of the window. Empty when the file is empty.</returns>
    private static string[] ReadTailLines(string filePath)
    {
        const int TailWindow = 8 * 1024;

        using FileStream file = new(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        long tailLength = Math.Min(file.Length, TailWindow);
        if (tailLength == 0)
            return [];

        file.Seek(-tailLength, SeekOrigin.End);

        using StreamReader reader = new(file);
        string tail = reader.ReadToEnd();

        string[] lines = tail.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (lines.Length > 0 && !tail.EndsWith('\n'))
            lines = lines[..^1];

        return lines;
    }

    /// <summary>Reads the sequence number from one serialized event line.</summary>
    /// <remarks>The envelope's sequence number precedes its data in serialization order, so the first occurrence of the field name on a line is the envelope's.</remarks>
    /// <param name="line">The serialized event line.</param>
    /// <param name="seq">The sequence number read. Zero when the line carries none.</param>
    /// <returns>True when the line carries a positive sequence number; false otherwise.</returns>
    private static bool TryExtractSeq(string line, out long seq)
    {
        seq = 0;

        int start = line.IndexOf("\"seq\":", StringComparison.Ordinal);
        if (start < 0)
            return false;

        int valueStart = start + "\"seq\":".Length;
        int end = valueStart;
        while (end < line.Length && char.IsAsciiDigit(line[end]))
            end++;

        return long.TryParse(line[valueStart..end], out seq) && seq > 0;
    }

    /// <summary>Builds the stream-created event with its sequence number.</summary>
    /// <remarks>
    /// The hashes are null: the archetype hash rides the run-started event, and the config hash needs config
    /// machinery that does not exist yet. The instance and project references are known at creation, so the
    /// birth record names both.
    /// </remarks>
    /// <param name="seq">Sequence number to record on the event.</param>
    /// <param name="streamId"></param>
    /// <param name="instanceRef">Id of the instance the stream was created from.</param>
    /// <param name="projectRef">Id of the project the stream was created in.</param>
    /// <returns>The stream-created event. Never null.</returns>
    private static EventEnvelope CreateStreamCreatedEnvelope(long seq, string streamId, string instanceRef, string projectRef) => WithSeq(
        new EventEnvelope(
            type: StructuralEventTypes.StreamCreated,
            schemaVersion: EventEnvelope.CurrentSchemaVersion,
            timestamp: DateTimeOffset.UtcNow,
            runId: null,
            parentRunId: null,
            nodeId: null,
            nodeType: null,
            loopContext: null,
            seq: null,
            data: new StreamCreatedData(
                streamId:  streamId,
                instanceRef: instanceRef,
                projectRef: projectRef,
                archetypeHash: null,
                configHash: null),
            contentInfos: null),
        seq: seq);

    /// <summary>Returns a copy of an envelope with a sequence number.</summary>
    /// <param name="envelope">The envelope to copy.</param>
    /// <param name="seq">Sequence number to record.</param>
    /// <returns>The copied envelope. Never null.</returns>
    private static EventEnvelope WithSeq(EventEnvelope envelope, long seq) => new(
        type: envelope.Type,
        schemaVersion: envelope.SchemaVersion,
        timestamp: envelope.Timestamp,
        runId: envelope.RunId,
        parentRunId: envelope.ParentRunId,
        nodeId: envelope.NodeId,
        nodeType: envelope.NodeType,
        loopContext: envelope.LoopContext,
        seq: seq,
        data: envelope.Data,
        contentInfos: envelope.ContentInfos);

    private static async Task WriteEnvelopeAsync(StreamWriter writer, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        string line = JsonSerializer.Serialize(envelope, SpondereJson.Options);
        await writer.WriteLineAsync(line.AsMemory(), cancellationToken);
    }
}
