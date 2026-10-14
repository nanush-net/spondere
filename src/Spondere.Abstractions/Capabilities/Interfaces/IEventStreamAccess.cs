using Spondere.Abstractions.Events;

namespace Spondere.Abstractions.Capabilities.Interfaces;

// Run-scoped capability (CapabilityNames.StreamAccess) for reading the run's
// stream data. First consumer: the extractor (D-GE-062). Future consumers:
// content resolution, audit, debug. Lifetime bound to the run (D-GE-064).
public interface IEventStreamAccess
{
    string StreamId { get; }

    Task<IReadOnlyList<EventEnvelope>> ReadEventsAsync(
        string streamId, EventFilter? filter, int fromSeq = 0, CancellationToken cancellationToken = default);

    Task<ReadOnlyMemory<byte>?> GetContentAsync(
        string contentRef, CancellationToken cancellationToken = default);
}

// Event-filter for ReadEventsAsync. Both fields optional, OR within a field;
// null means read all. Plugin-facing type.
public sealed record EventFilter
{
    public IReadOnlyList<string>? EventTypes { get; init; }

    public IReadOnlyList<string>? NodeTypes { get; init; }
}
