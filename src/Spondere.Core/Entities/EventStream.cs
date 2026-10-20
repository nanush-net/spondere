using Spondere.Core.Config;

namespace Spondere.Core.Entities;

/// <summary>An event stream: the record that owns a stream's identity and metadata.</summary>
public sealed record EventStream : ISpondereEntity
{
    /// <summary>The server-minted stream id.</summary>
    public string Id { get; }

    /// <summary>The stream's display name.</summary>
    /// <value>Set by the user.</value>
    public string Name { get; }

    /// <summary>The instance the stream relates to.</summary>
    /// <value>The instance id, or null when the stream is not tied to an instance.</value>
    public string? InstanceRef { get; }

    /// <summary>Creates an event stream.</summary>
    /// <param name="id">Server-minted stream id.</param>
    /// <param name="name">Display name given by the user.</param>
    /// <param name="instanceRef">Related instance id, or null.</param>
    public EventStream(string id, string name, string? instanceRef)
    {
        Id = id;
        Name = name;
        InstanceRef = instanceRef;
    }
}
