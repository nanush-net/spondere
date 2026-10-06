using Spondere.Core.Config;

namespace Spondere.Core.Events;

// An event stream - the object that owns a stream's identity and metadata.
public sealed record EventStream : ISpondereEntity
{
    public string Id { get; }                 // server-minted Event Stream ID

    public string Name { get; }               // user-given display name

    public string? InstanceRef { get; }       // related Graph Instance id

    public EventStream(string id, string name, string? instanceRef)
    {
        Id = id;
        Name = name;
        InstanceRef = instanceRef;
    }
}
