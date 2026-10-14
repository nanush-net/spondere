using System.Text.Json;
using Spondere.Core;
using Spondere.Abstractions.Events;
using Spondere.Core.Events;
using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

// Per-stream append-only JSON Lines store. The store is the single appender.
// StreamCreated is written at creation time via InitializeAsync (called by
// EventStreamService), not lazily on first append. Every event takes the
// next seq from the shared server-global sequencer - one authoritative order
// across all streams. A pre-existing file (prior boot) is detected and
// StreamCreated is not re-emitted. Flush to disk before returning; the
// confirmation the engine awaits is durable.
internal sealed class FileEventStreamStore : IEventStreamStore
{
    private readonly string _eventStreamId;
    private readonly EventSequencer _sequencer;
    private readonly SemaphoreSlim _writeGate = new(1, 1);

    // Set by InitializeAsync or by detecting a pre-existing file.
    private bool _streamCreated;

    internal FileEventStreamStore(string eventStreamId, string rootDirectory, EventSequencer sequencer)
    {
        _eventStreamId = eventStreamId;
        _sequencer = sequencer;

        // Root is resolved once at composition; the store only places its file.
        FilePath = Path.Combine(rootDirectory, $"{_eventStreamId}.jsonl");
    }

    internal string FilePath { get; }

    // Called by EventStreamService at creation time. Writes StreamCreated as
    // the tape's first event. If the file already exists (prior boot), the
    // stream is already initialized and this is a no-op.
    internal async Task InitializeAsync(CancellationToken cancellationToken)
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
            EventEnvelope streamCreated = CreateStreamCreatedEnvelope(birthSeq);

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

    public async ValueTask<EventEnvelope> AppendAsync(string eventStreamId, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (eventStreamId != _eventStreamId)
            throw new InvalidOperationException($"Store serves event stream '{_eventStreamId}', append targeted '{eventStreamId}'.");

        await _writeGate.WaitAsync(cancellationToken);
        try
        {
            // A pre-existing file means the stream was created in a prior boot.
            // The service prevents double-creation within one process; this
            // handles the reboot case. StreamCreated is not re-emitted.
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

    public ValueTask<IReadOnlyList<string>> ReadAfterAsync(string eventStreamId, long seq, CancellationToken cancellationToken)
    {
        if (eventStreamId != _eventStreamId)
            throw new InvalidOperationException($"Store serves event stream '{_eventStreamId}', read targeted '{eventStreamId}'.");

        if (!File.Exists(FilePath))
            return new(Array.Empty<string>());

        List<string> lines = new();

        foreach (string line in File.ReadLines(FilePath))
        {
            if (TryExtractSeq(line, out long lineSeq) && lineSeq > seq)
                lines.Add(line);
        }

        return new((IReadOnlyList<string>)lines);
    }

    public ValueTask<IReadOnlyList<string>> ReadAllAsync(string eventStreamId, CancellationToken cancellationToken)
    {
        if (eventStreamId != _eventStreamId)
            throw new InvalidOperationException($"Store serves event stream '{_eventStreamId}', read targeted '{eventStreamId}'.");

        if (!File.Exists(FilePath))
            return new(Array.Empty<string>());

        return new((IReadOnlyList<string>)File.ReadLines(FilePath).ToList());
    }

    // Boot recovery: one tail read per stream file - the tip carries the
    // stream's max seq (appends are ordered), so history depth is never read.
    // The composition derives the boot floor as max(cursor, this).
    internal static long RecoverMaxSeq(string root)
    {
        long max = 0;

        if (!Directory.Exists(root))
            return max;

        foreach (string filePath in Directory.EnumerateFiles(root, "*.jsonl", SearchOption.AllDirectories))
            max = Math.Max(max, ReadTailSeq(filePath));

        return max;
    }

    private static long ReadTailSeq(string filePath)
    {
        // Envelope lines are small (~300 bytes); the window covers the tip line.
        const int TailWindow = 8 * 1024;

        using FileStream file = new(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        long tailLength = Math.Min(file.Length, TailWindow);
        if (tailLength == 0)
            return 0;

        file.Seek(-tailLength, SeekOrigin.End);

        using StreamReader reader = new(file);
        string tail = reader.ReadToEnd();
        string[] lines = tail.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        // Lines are ordered, so the last parsable line carries the stream's max
        // seq. A torn tail from a crash mid-append loses that seq - the cursor
        // still holds it.
        for (int i = lines.Length - 1; i >= 0; i--)
        {
            if (TryExtractSeq(lines[i], out long seq))
                return seq;
        }

        return 0;
    }

    // The envelope's seq precedes data in serialization order, so the first
    // `"seq":` occurrence on a line is the envelope's.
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

    // StreamCreated with null data fields - archetype_hash rides RunStarted
    // as graph_hash; instance/config hashes need config machinery that does
    // not exist yet.
    private static EventEnvelope CreateStreamCreatedEnvelope(long seq) => WithSeq(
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
            data: new StreamCreatedData(instanceRef: null, archetypeHash: null, configHash: null)),
        seq: seq);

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
        data: envelope.Data);

    private static async Task WriteEnvelopeAsync(StreamWriter writer, EventEnvelope envelope, CancellationToken cancellationToken)
    {
        string line = JsonSerializer.Serialize(envelope, SpondereJson.Options);
        await writer.WriteLineAsync(line.AsMemory(), cancellationToken);
    }
}