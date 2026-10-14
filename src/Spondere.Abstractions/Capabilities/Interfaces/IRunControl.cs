namespace Spondere.Abstractions.Capabilities.Interfaces;

// Capability CapabilityNames.RunControl. Future run verbs (pause, resume, status) extend this interface.
public interface IRunControl
{
    void Stop(string? reason);
}