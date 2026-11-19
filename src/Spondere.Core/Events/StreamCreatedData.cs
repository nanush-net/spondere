namespace Spondere.Core.Events;

/// <summary>The payload of a stream-created event.</summary>
/// <remarks>Carries the identity of what the stream was created from, so a reader can tell which graph, config, and project produced it.</remarks>
public sealed record StreamCreatedData
{
    /// <summary>The stream ID.</summary>
    /// <value>The stream id, or null.</value>
    public string? StreamId { get; }

    /// <summary>The instance the stream was created from.</summary>
    /// <value>The instance id, or null.</value>
    public string? InstanceRef { get; }

    /// <summary>The project the stream was created in.</summary>
    /// <value>The project id, or null.</value>
    public string? ProjectRef { get; }

    /// <summary>The archetype's hash at the time the stream was created.</summary>
    /// <value>The hash, or null.</value>
    public string? ArchetypeHash { get; }

    /// <summary>The config's hash at the time the stream was created.</summary>
    /// <value>The hash, or null.</value>
    public string? ConfigHash { get; }

    /// <summary>Creates the payload for a stream-created event.</summary>
    /// <param name="streamId">The Stream ID</param>
    /// <param name="instanceRef">Instance the stream was created from, or null.</param>
    /// <param name="projectRef">Project the stream was created in, or null.</param>
    /// <param name="archetypeHash">Archetype hash, or null.</param>
    /// <param name="configHash">Config hash, or null.</param>
    public StreamCreatedData(string? streamId, string? instanceRef, string? projectRef, string? archetypeHash, string? configHash)
    {
        StreamId = streamId;
        InstanceRef = instanceRef;
        ProjectRef = projectRef;
        ArchetypeHash = archetypeHash;
        ConfigHash = configHash;
    }
}
