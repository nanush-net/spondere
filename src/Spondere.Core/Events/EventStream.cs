namespace Spondere.Core.Events;

public sealed record EventStream
{
    public string StreamId { get; }

    public string Name { get; }

    public EventStream(Guid id, string name)
    {
        StreamId = $"stream-{id}";
        Name = name;
    }
}