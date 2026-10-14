using Spondere.Abstractions.Events;

namespace Spondere.Core.Events;

public interface IEventSink
{
    ValueTask<EventEnvelope> AppendAsync(EventEnvelope envelope, CancellationToken cancellationToken);
}
