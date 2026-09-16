namespace Spondere.Core.Events;

public interface IEventStore
{
    ValueTask<EventEnvelope> AppendAsync(string streamId, EventEnvelope envelope, CancellationToken cancellationToken);

    ValueTask<IReadOnlyList<string>> ReadAfterAsync(string streamId, long seq, CancellationToken cancellationToken);

    ValueTask<IReadOnlyList<string>> ReadAllAsync(string streamId, CancellationToken cancellationToken);
}