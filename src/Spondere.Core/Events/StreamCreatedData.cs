namespace Spondere.Core.Events;

/// <summary>The payload of a stream-created event.</summary>
/// <remarks>Carries the identity of what the stream was created from, so a reader can tell which graph and config produced it.</remarks>
public sealed record StreamCreatedData
{
    /// <summary>The instance the stream was created from.</summary>
    /// <value>The instance id, or null.</value>
    public string? InstanceRef { get; }

    /// <summary>The archetype's hash at the time the stream was created.</summary>
    /// <value>The hash, or null.</value>
    public string? ArchetypeHash { get; }

    /// <summary>The config's hash at the time the stream was created.</summary>
    /// <value>The hash, or null.</value>
    public string? ConfigHash { get; }

    /// <summary>Creates the payload for a stream-created event.</summary>
    /// <param name="instanceRef">Instance the stream was created from, or null.</param>
    /// <param name="archetypeHash">Archetype hash, or null.</param>
    /// <param name="configHash">Config hash, or null.</param>
    public StreamCreatedData(string? instanceRef, string? archetypeHash, string? configHash)
    {
        InstanceRef = instanceRef;
        ArchetypeHash = archetypeHash;
        ConfigHash = configHash;
    }
}
