using System.Text.Json;
using Spondere.Core.Events;

namespace Spondere.Client.Demo;

internal sealed class ConsoleEventSink : IEventSink
{
    public ValueTask<EventEnvelope> AppendAsync(EventEnvelope envelope, CancellationToken cancellationToken)
    {
        Console.WriteLine(JsonSerializer.Serialize(envelope, EventJsonOptions));
        return ValueTask.FromResult(envelope);
    }

    private static readonly JsonSerializerOptions EventJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };
}
