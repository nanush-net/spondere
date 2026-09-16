namespace Spondere.Core.Events;

public sealed record StreamCreatedData
{
    public string? InstanceRef { get; }

    public string? ArchetypeHash { get; }

    public string? ConfigHash { get; }

    public StreamCreatedData(string? instanceRef, string? archetypeHash, string? configHash)
    {
        InstanceRef = instanceRef;
        ArchetypeHash = archetypeHash;
        ConfigHash = configHash;
    }
}